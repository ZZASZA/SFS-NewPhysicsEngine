using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SFS;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;

namespace NewPhysicsEngine
{
    /// <summary>
    /// N-body orbit mode v3.1 (osculating-orbit propagation + tidal perturbation Euler updates).
    ///   - Ship state = one osculating Orbit (Kepler conic relative to the primary body)
    ///   - Each step: tidal perturbation nudges the velocity vector -> rebuild osculating orbit
    ///   - Position = analytic Kepler propagation (stable, fast, no energy drift)
    ///   - Orbit line = the osculating orbit (vanilla DrawSolid redraws every frame -> live)
    ///   - Primary body switches automatically near another body (e.g. Earth -> Moon)
    /// Perturbation formula (standard restricted three-body tidal term):
    ///   a_p = sum_{i != main} [ mu_i*(R_i-R_m-r)/|...|^3 - mu_i*(R_i-R_m)/|...|^3 ]
    ///   (gravity of other bodies on ship minus on primary; zero when r = 0)
    /// </summary>
    public static class NBodyOrbitPatch
    {
        public static bool NBodyEnabled = true;

        private sealed class State
        {
            public Orbit Orbit;      // osculating orbit (relative to primary)
            public double Time;      // orbit validity time
            public double SwitchCooldownUntil;   // no primary-body switch before this time (60s cooldown)
            public bool Initialized;
        }

        private static readonly ConditionalWeakTable<Trajectory, State> Cache = new ConditionalWeakTable<Trajectory, State>();

        private static State GetState(Trajectory t) => Cache.GetOrCreateValue(t);

        // ---- planet position cache (refreshed once per step; shared by perturbation & nearest-body) ----
        private static readonly List<Planet> _planets = new List<Planet>();
        private static double[] _px, _py, _pmass;
        private static double _cacheT = double.NaN;

        private static void RefreshPlanetCache(double t)
        {
            _planets.Clear();
            foreach (var kv in Base.planetLoader.planets)
                if (kv.Value != null) _planets.Add(kv.Value);

            if (_px == null || _px.Length != _planets.Count)
            {
                _px = new double[_planets.Count];
                _py = new double[_planets.Count];
                _pmass = new double[_planets.Count];
            }
            for (int i = 0; i < _planets.Count; i++)
            {
                Double2 pos = _planets[i].GetSolarSystemPosition(t);
                _px[i] = pos.x;
                _py[i] = pos.y;
                _pmass[i] = _planets[i].mass;
            }
            _cacheT = t;
        }

        private static int IndexOfPlanet(Planet p)
        {
            for (int i = 0; i < _planets.Count; i++)
                if (ReferenceEquals(_planets[i], p)) return i;
            return -1;
        }

        /// <summary>Planet global velocity (recursive analytic; only used on primary-body switch)</summary>
        private static Double2 PlanetGlobalVelocity(Planet p, double time)
        {
            if (!p.data.hasOrbit || p.orbit == null) return Double2.zero;
            Location l = p.orbit.GetLocation(time);
            return l.velocity + (p.parentBody != null ? PlanetGlobalVelocity(p.parentBody, time) : Double2.zero);
        }

        // ---------------- Patch 1: Trajectory.GetLocation ----------------

        [HarmonyPatch(typeof(Trajectory), "GetLocation", new Type[] { typeof(double) })]
        private static class GetLocationPatch
        {
            static bool Prefix(Trajectory __instance, double time, ref Location __result)
            {
                try
                {
                    if (!NBodyEnabled || Base.planetLoader == null || Base.planetLoader.planets == null
                        || Base.planetLoader.planets.Count < 2 || __instance.paths == null || __instance.paths.Count == 0)
                        return true;

                    State st = GetState(__instance);
                    if (!st.Initialized)
                    {
                        // initialize from the vanilla analytic orbit (Stationary segments fall back to vanilla)
                        if (!(__instance.paths[0] is Orbit initOrbit)) return true;
                        st.Orbit = initOrbit;
                        st.Time = time;
                        st.Initialized = true;
                    }

                    // propagate to `time` (tidal perturbation + primary-body switch)
                    double t = st.Time;
                    while (time - t > 1e-9)
                    {
                        RefreshPlanetCache(t);   // planet positions once per step (shared)

                        Location loc = st.Orbit.GetLocation(t);
                        Planet main = loc.planet;
                        int mainIdx = IndexOfPlanet(main);

                        // distance-adaptive step: small near a body (fast-changing tidal field,
                        // e.g. lunar flyby), large in interplanetary space; capped at 50 substeps/frame
                        double distToMain = System.Math.Sqrt(loc.position.x * loc.position.x + loc.position.y * loc.position.y);
                        double h = System.Math.Max(5.0, System.Math.Min(300.0, distToMain / 20000.0));
                        h = System.Math.Max(h, (time - t) / 50.0);
                        h = System.Math.Min(h, time - t);

                        // ship global position/velocity
                        Double2 shipGlobal = main.GetSolarSystemPosition(t) + loc.position;
                        Double2 shipVelGlobal = loc.velocity + (mainIdx >= 0 ? PlanetGlobalVelocity(main, t) : Double2.zero);

                        // nearest body -> primary switch (60s cooldown to avoid L1/L2 chatter)
                        Planet nearest = main;
                        if (t >= st.SwitchCooldownUntil)
                        {
                            double bestD = double.PositiveInfinity;
                            for (int i = 0; i < _planets.Count; i++)
                            {
                                double dx = _px[i] - shipGlobal.x, dy = _py[i] - shipGlobal.y;
                                double d = dx * dx + dy * dy;
                                if (d < bestD) { bestD = d; nearest = _planets[i]; }
                            }
                        }
                        if (!ReferenceEquals(nearest, main))
                        {
                            Double2 Rn = nearest.GetSolarSystemPosition(t);
                            Double2 relPos = shipGlobal - Rn;
                            Double2 relVel = shipVelGlobal - PlanetGlobalVelocity(nearest, t);
                            Location sw = new Location(t, nearest, relPos, relVel);
                            bool swOk;
                            Orbit swOrbit = Orbit.TryCreateOrbit(sw, calculateTimeParameters: true, calculateEncounters: false, out swOk);
                            if (swOk)
                            {
                                st.Orbit = swOrbit;
                                loc = st.Orbit.GetLocation(t);
                                main = nearest;
                                mainIdx = IndexOfPlanet(main);
                                st.SwitchCooldownUntil = t + 60.0;   // 60s switch cooldown
                            }
                        }

                        // tidal perturbation (relative to primary; cached planet positions)
                        Double2 ap = Double2.zero;
                        Double2 Rm = main.GetSolarSystemPosition(t);
                        Double2 shipG = Rm + loc.position;
                        for (int i = 0; i < _planets.Count; i++)
                        {
                            if (i == mainIdx) continue;
                            double dSx = _px[i] - shipG.x, dSy = _py[i] - shipG.y;
                            double dMx = _px[i] - Rm.x, dMy = _py[i] - Rm.y;
                            double rs2 = dSx * dSx + dSy * dSy;
                            double rm2 = dMx * dMx + dMy * dMy;
                            if (rs2 < 1e-9) continue;
                            double rs = System.Math.Sqrt(rs2), rm = System.Math.Sqrt(rm2);
                            double aS = _pmass[i] / (rs2 * rs), aM = _pmass[i] / (rm2 * rm);
                            ap.x += dSx * aS - dMx * aM;
                            ap.y += dSy * aS - dMy * aM;
                        }

                        // Perturbation corrects only the VELOCITY; position is propagated analytically
                        // by Kepler (never use Euler on position: 0.5*g*h^2 ~ 2.5km/step would shred the orbit)
                        Double2 vel2 = new Double2(loc.velocity.x + ap.x * h, loc.velocity.y + ap.y * h);
                        Location lt = new Location(t, main, loc.position, vel2);
                        bool ok;
                        Orbit next = Orbit.TryCreateOrbit(lt, calculateTimeParameters: true, calculateEncounters: false, out ok);
                        if (ok) st.Orbit = next;
                        t += h;
                    }
                    st.Time = time;

                    // expose the osculating orbit for drawing
                    if (__instance.paths.Count > 0) __instance.paths[0] = st.Orbit;
                    else __instance.paths.Add(st.Orbit);

                    __result = st.Orbit.GetLocation(time);
                    return false;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[NewPhysicsEngine] N-body GetLocation fell back to vanilla: " + e.Message);
                    return true;
                }
            }
        }

        // ---------------- Patch 2: disable analytic segment transitions ----------------

        [HarmonyPatch(typeof(Trajectory), "CheckPathTransition")]
        private static class CheckPathPatch
        {
            static bool Prefix(Trajectory __instance)
            {
                return !NBodyEnabled;
            }
        }
    }
}

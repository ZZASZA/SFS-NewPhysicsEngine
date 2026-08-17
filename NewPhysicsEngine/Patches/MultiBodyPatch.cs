using System;
using HarmonyLib;
using SFS;
using SFS.WorldBase;
using UnityEngine;

namespace NewPhysicsEngine
{
    /// <summary>
    /// Patch 2: N-body gravitational perturbation (Principia-style minimal implementation).
    /// Target: Planet.GetGravity(Double2) - the real-time physics gravity source (Physics.cs:152-166).
    /// Original: returns only the single primary body's gravity (-pos_hat * mu / r^2, Planet.cs:196-198).
    /// New: adds the gravity of every other body (ship feels Sun + Earth + Moon + ... simultaneously).
    /// Effect: flybys and slingshots bend the trajectory smoothly in real-time physics.
    /// Orbit mode (analytical Kepler) is handled by NBodyOrbitPatch - consistent on both sides.
    /// </summary>
    [HarmonyPatch(typeof(Planet), "GetGravity", new Type[] { typeof(Double2) })]
    public static class MultiBodyPatch
    {
        private static int _logCount;

        static void Postfix(Planet __instance, Double2 position, ref Double2 __result)
        {
            try
            {
                if (!ModConfig.NBody) return;   // feature toggle`n                if (Base.planetLoader == null || Base.planetLoader.planets == null) return;
                var planets = Base.planetLoader.planets;
                if (planets.Count < 2) return;

                // ship global position = primary body global position + ship-relative vector
                // (GetGravity input is relative to the primary body)
                Double2 shipGlobal = __instance.GetSolarSystemPosition() + position;
                double mainGravity = __instance.mass / position.sqrMagnitude;   // for diagnostics
                double perturbation = 0;   // actual summed acceleration mu/r^2
                int count = 0;

                foreach (var kv in planets)
                {
                    Planet p = kv.Value;
                    if (p == null || ReferenceEquals(p, __instance)) continue;
                    Double2 d = p.GetSolarSystemPosition() - shipGlobal;   // points toward body p
                    double r2 = d.sqrMagnitude;
                    if (r2 < 1e-9) continue;
                    double r = System.Math.Sqrt(r2);
                    // add d * (mu / r^3) = mu * d_hat / r^2
                    __result += d * (p.mass / (r2 * r));
                    perturbation += p.mass / r2;
                    count++;
                }

                // diagnostics: first 30 executions only
                if (_logCount < 30)
                {
                    _logCount++;
                    Debug.Log($"[NewPhysicsEngine][N-Body] primary={__instance.name} mainG={mainGravity:F4} m/s^2 " +
                              $"bodies={count} perturbation={perturbation:F6} m/s^2");
                }
            }
            catch (Exception e)
            {
                // never break vanilla physics
                Debug.LogWarning("[NewPhysicsEngine] N-Body realtime patch skipped: " + e.Message);
            }
        }
    }
}

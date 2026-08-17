using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SFS.World;
using SFS.World.Drag;
using UnityEngine;

namespace NewPhysicsEngine
{
    /// <summary>
    /// FAR-style aerodynamics (Postfix additive approach - the original drag pipeline is untouched):
    ///   - Airfoil polar curve (Slender rocket body) with Catmull-Rom smooth interpolation
    ///   - Mach compressibility corrections (transonic wave drag x3.5, supersonic lift x0.75)
    ///   - Lift applied at the center of pressure (aerodynamic moment -> attitude coupling)
    ///   - Angle-of-attack drag bonus capped at 2x base drag (prevents tumbling-reentry braking explosion)
    ///   - At zero AoA the additive forces are exactly zero -> identical to vanilla
    /// Amplitudes are calibrated to the 1:20 world: lift peak = 1.2x the vanilla drag force
    /// (using FAR absolute values against vanilla's effective Cd=1.5 would give absurd ~80g lift).
    /// </summary>
    [HarmonyPatch(typeof(AeroModule), "ApplyForce")]
    public static class LiftStallPatch
    {
        private static readonly MethodInfo CalculateDragForce =
            AccessTools.Method(typeof(AeroModule), "CalculateDragForce");

        private static readonly AirfoilModel RocketAirfoil = AirfoilModel.Create(AirfoilType.Slender);

        /// <summary>1:20-calibrated lift amplitude: lift at stall AoA = LiftPeakRatio x vanilla drag force</summary>
        public const float LiftPeakRatio = 1.2f;

        private static int _logCount;

        static void Postfix(AeroModule __instance, List<Surface> exposedSurfaces, Location location, Matrix2x2 localToWorld)
        {
            try
            {
                if (!ModConfig.Aero) return;   // feature toggle`n                if (CalculateDragForce == null) return;
                if (!(__instance is Aero_Rocket aero) || aero.rocket == null || aero.rocket.rb2d == null)
                    return;

                Vector2 vel = (Vector2)location.velocity.ToVector2;
                if (vel.sqrMagnitude < 1f) return;

                // angle of attack: rocket heading vs velocity direction
                Vector2 up = aero.rocket.transform.up;
                float alpha = AeroModel.NormalizeAngle(
                    Mathf.Atan2(up.y, up.x) - Mathf.Atan2(vel.y, vel.x));

                // vanilla drag baseline (recomputed for ratio only - the already-applied drag is untouched)
                var tuple = (ValueTuple<float, Vector2>)CalculateDragForce.Invoke(null, new object[] { exposedSurfaces });
                float dragArea = tuple.Item1;
                Vector2 center = tuple.Item2;
                float rho = (float)location.planet.GetAtmosphericDensity(location.Height);
                float force = dragArea * 1.5f * (float)location.velocity.sqrMagnitude * rho;

                // FAR-style: airfoil polar SHAPE + Mach corrections; amplitude calibrated to the 1:20 baseline
                double mach = MachCorrectionModel.Mach(vel.magnitude);
                double clShape = RocketAirfoil.Cl(alpha);                            // signed shape
                double clMax = Math.Abs(RocketAirfoil.Cl(RocketAirfoil.StallAngle));
                double cdRel = RocketAirfoil.Cd(alpha) / RocketAirfoil.Cd(0);        // relative to zero AoA
                float machCl = (float)MachCorrectionModel.ClFactor(mach);
                float machCd = (float)MachCorrectionModel.CdFactor(mach);

                Vector2 vHat = vel.normalized;

                // 1) Lift = vanilla drag x normalized Cl shape x peak ratio x Mach factor
                //    (zero at 0 AoA; 1.2x vanilla drag at stall - same order as drag, 1:20-consistent)
                Vector2 liftDir = new Vector2(-vHat.y, vHat.x);
                if (Vector2.Dot(liftDir, up) < 0) liftDir = -liftDir;
                float clNorm = (float)(clShape / clMax);                            // -1..1 normalized
                Vector2 fLift = liftDir * (force * clNorm * LiftPeakRatio * machCl);

                // lift envelope protection: never exceed 2x the ship's weight
                // (prevents "paper plane takeoff" at extreme speed, e.g. >2 km/s)
                float maxLift = aero.rocket.rb2d.mass * 9.8f * 2.0f;
                if (fLift.magnitude > maxLift)
                    fLift = fLift.normalized * maxLift;

                // 2) AoA drag bonus = vanilla drag x (Cd(alpha)/Cd(0) - 1) x Mach, capped at 2x
                //    (zero at 0 AoA -> identical to vanilla)
                float dragExtra = Mathf.Max(0f, Mathf.Min((float)(cdRel - 1.0) * machCd, 2.0f));
                Vector2 fDragExtra = -vHat * (force * dragExtra);

                Vector2 fTotal = fLift + fDragExtra;

                // applied at the center of pressure (aerodynamic moment -> attitude coupling)
                Vector2 centerWorld = localToWorld * center;
                centerWorld = Vector2.Lerp(aero.rocket.rb2d.worldCenterOfMass, centerWorld, 0.2f);

                if (!float.IsNaN(fTotal.x + fTotal.y + centerWorld.x + centerWorld.y) && fTotal.sqrMagnitude > 1f)
                {
                    aero.rocket.rb2d.AddForceAtPosition(fTotal, centerWorld, ForceMode2D.Force);
                }

                _logCount++;
                if (_logCount % 120 == 0)
                {
                    Debug.Log($"[NewPhysicsEngine][Aero] alpha={alpha * Mathf.Rad2Deg:F1}deg M={mach:F1} ClNorm={clNorm:F2} CdRel={cdRel:F2} " +
                              $"v={vel.magnitude:F0} m/s h={location.Height:F0} m lift={fLift.magnitude:F0} N aoaDrag={fDragExtra.magnitude:F0} N");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[NewPhysicsEngine] Aero postfix skipped: " + e.Message);
            }
        }
    }
}

using System;
using HarmonyLib;
using SFS;
using UnityEngine;

namespace SFSRealPhysics
{
    /// <summary>
    /// Patch 1: Heating model replacement.
    /// Target: AeroFormula.GetTemperature (private instance method, struct).
    ///   Original: T = v^velPow * rho^(1/densityPow) / m + offset (AeroFormula.cs:43-69)
    ///   New:      T = K * sqrt(rho) * v^3 (Sutton-Graves simplified)
    /// Keeps difficulty scaling, climb cooling, minimum-heat threshold and 2000K softening.
    /// Output is in SFS temperature scale (target temperature for HeatManager.ApplyHeat).
    /// </summary>
    [HarmonyPatch(typeof(AeroFormula), "GetTemperature")]
    public static class HeatingPatch
    {
        /// <summary>
        /// Heating coefficient, calibrated to SFS 1:20 data (sea-level density 0.005,
        /// atmosphere 30km/curve 10, reentry v ~1500-2300 m/s):
        ///   5km/1500m/s -> ~10362 (softened ~7575); 0km/1000m/s -> ~7071 (softened ~5381).
        /// Normal parts (tolerance 1000) disintegrate within 1-2s of peak window;
        /// heat shields (6000) hold for a few seconds - a distinctly hot reentry feel.
        /// </summary>
        public const double K = 1.2e-4;

        static bool Prefix(double velocity, double velocity_Y, double density, float minHeatVelocity, ref float __result)
        {
            // ---- same preprocessing as the original ----
            float hvm = Base.worldBase.settings.difficulty.HeatVelocityMultiplier;
            velocity /= hvm;
            velocity_Y /= hvm;
            double minHeat = minHeatVelocity / hvm;
            if (velocity_Y > 0.0)
            {
                velocity -= Math.Min(velocity_Y * 2.5, velocity * 0.5);   // climb cooling
            }

            // ---- new model: q ~ sqrt(rho) * v^3 ----
            if (density <= 0 || velocity <= 0)
            {
                __result = 0f;
                return false;
            }
            double t = K * Math.Sqrt(density) * velocity * velocity * velocity;

            // minimum-heat gate (same form as original cap)
            double cap = (velocity - minHeat) * 6.0;
            if (t > cap) t = cap;
            // 2000K softening
            if (t > 2000.0) t = 2000.0 + (t - 2000.0) / 1.5;

            __result = t > 0 ? (float)t : 0f;
            return false; // skip original
        }
    }
}

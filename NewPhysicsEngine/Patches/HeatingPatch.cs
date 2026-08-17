using System;
using HarmonyLib;
using SFS;
using UnityEngine;

namespace NewPhysicsEngine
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
        /// Heating coefficient, calibrated to SFS 1:20 Earth data (sea-level density 0.005,
        /// atmosphere 30km/curve 10, reentry v ~1500-2300 m/s).
        /// Normal parts (tolerance 1000) disintegrate within 1-2s of the peak window.
        /// </summary>
        public const double K = 1.2e-4;

        /// <summary>
        /// Per-planet normalized coefficient: K * sqrt(0.005 / planet_density).
        /// Normalizes the heat feel across bodies with different atmosphere densities
        /// (a denser atmosphere must not overheat with the Earth-calibrated K).
        /// Set by PerPlanetHeatingPatch from the current planet's atmospherePhysics.density.
        /// </summary>
        public static double CurrentK = K;

        static bool Prefix(double velocity, double velocity_Y, double density, float minHeatVelocity, ref float __result)
        {
            if (!ModConfig.Heating) return true;   // feature toggle: fall through to vanilla`n`n            // ---- same preprocessing as the original ----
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
            double t = CurrentK * Math.Sqrt(density) * velocity * velocity * velocity;

            // minimum-heat gate (same form as original cap)
            double cap = (velocity - minHeat) * 6.0;
            if (t > cap) t = cap;
            // 2000K softening
            if (t > 2000.0) t = 2000.0 + (t - 2000.0) / 1.5;

            __result = t > 0 ? (float)t : 0f;
            return false; // skip original
        }
    }

    /// <summary>
    /// Per-planet heating normalization. Target: AeroModule.GetTemperatureAndShockwave (static, AeroModule.cs:164-180).
    /// Reads the current planet's atmospherePhysics.density and sets HeatingPatch.CurrentK
    /// so the heat feel is consistent across bodies (Earth-calibrated K against denser atmospheres).
    /// </summary>
    [HarmonyPatch(typeof(SFS.World.Drag.AeroModule), "GetTemperatureAndShockwave")]
    public static class PerPlanetHeatingPatch
    {
        static void Prefix(SFS.World.Location location)
        {
            try
            {
                if (!ModConfig.Heating) return;   // feature toggle
                if (location?.planet?.data?.hasAtmospherePhysics == true)
                {
                    double d = location.planet.data.atmospherePhysics.density;
                    if (d > 1e-9)
                        HeatingPatch.CurrentK = HeatingPatch.K * Math.Sqrt(0.005 / d);
                    else
                        HeatingPatch.CurrentK = HeatingPatch.K;
                }
            }
            catch { /* keep last K */ }
        }
    }
}

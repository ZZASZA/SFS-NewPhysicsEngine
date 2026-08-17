using System;
using System.Reflection;
using HarmonyLib;
using ModLoader;
using UnityEngine;

namespace NewPhysicsEngine
{
    /// <summary>
    /// New Physics Engine v1.0 (Developer: Hakino)
    /// A Harmony-based, zero-invasion physics overhaul for Spaceflight Simulator:
    ///   1. N-body gravity (Principia-style): multi-body perturbation in real-time physics,
    ///      osculating-orbit N-body propagation under time warp, live-updating orbit lines.
    ///   2. FAR-style aerodynamics: airfoil polar curves + Mach corrections + lift/stall
    ///      applied at the center of pressure (calibrated to the 1:20 scale).
    ///   3. Heating model: q = k*sqrt(rho)*v^3 (calibrated to SFS 1:20 data).
    /// No original files are modified; delete the mod folder to fully uninstall.
    /// </summary>
    public class MainMod : Mod
    {
        private Harmony _harmony;

        public override string ModNameID => "newphysicsengine";
        public override string DisplayName => "New Physics Engine";
        public override string Author => "Hakino";
        public override string MinimumGameVersionNecessary => "1.5.11";
        public override string ModVersion => "1.2.0";
        public override string Description => "N-body gravity (Principia-style) + FAR-style aerodynamics + sqrt(rho)*v^3 heating. Zero-invasion Harmony patches.";

        public override void Load()
        {
            try
            {
                // feature toggles from config.txt
                ModConfig.Load(ModFolder);
                NBodyOrbitPatch.NBodyEnabled = ModConfig.NBody;

                _harmony = new Harmony("com.hakino.newphysicsengine");
                _harmony.PatchAll(Assembly.GetExecutingAssembly());
                Debug.Log("[NewPhysicsEngine] Harmony patches applied OK");
                Debug.Log("[NewPhysicsEngine] Config: nbody=" + ModConfig.NBody + " aero=" + ModConfig.Aero + " heating=" + ModConfig.Heating);
                Debug.Log("[NewPhysicsEngine] N-body orbit mode: " + (NBodyOrbitPatch.NBodyEnabled ? "ON" : "OFF"));
                Debug.Log("[NewPhysicsEngine] Aero: Slender airfoil + Mach corrections, lift peak = " +
                          LiftStallPatch.LiftPeakRatio.ToString("F1") + "x base drag");
                Debug.Log("[NewPhysicsEngine] Heating coefficient K=" + HeatingPatch.K.ToString("E2"));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.LogError("[NewPhysicsEngine] Patch application failed: " + e.Message);
            }
        }
    }
}

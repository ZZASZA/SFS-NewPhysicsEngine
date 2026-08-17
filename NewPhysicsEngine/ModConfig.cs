using System;
using System.IO;

namespace NewPhysicsEngine
{
    /// <summary>
    /// Feature toggles loaded from "config.txt" next to the mod DLL.
    /// Lines: feature=value (true/false). Unknown/empty lines are ignored.
    /// Example config.txt:
    ///   nbody=true
    ///   aero=true
    ///   heating=true
    /// </summary>
    public static class ModConfig
    {
        /// <summary>N-body gravity (realtime + orbit mode)</summary>
        public static bool NBody = true;

        /// <summary>FAR-style aerodynamics (lift / stall / Mach)</summary>
        public static bool Aero = true;

        /// <summary>sqrt(rho)*v^3 heating model</summary>
        public static bool Heating = true;

        public static void Load(string modFolder)
        {
            try
            {
                string path = Path.Combine(modFolder, "config.txt");
                if (!File.Exists(path)) return;   // defaults

                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    bool val = line.Substring(eq + 1).Trim().ToLowerInvariant() == "true" || line.Substring(eq + 1).Trim() == "1";
                    switch (key)
                    {
                        case "nbody": NBody = val; break;
                        case "aero": Aero = val; break;
                        case "heating": Heating = val; break;
                    }
                }
            }
            catch { /* keep defaults on any read error */ }
        }
    }
}

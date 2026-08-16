using System;

namespace NewPhysicsEngine
{
    /// <summary>
    /// Angle utilities and legacy simplified polar curves (kept for reference/compatibility).
    /// Active aerodynamics use AirfoilModel (FAR-style airfoil database).
    /// </summary>
    public static class AeroModel
    {
        // ---- legacy simplified polar curve constants ----
        public const float ClSlope = 5.5f;
        public const float StallAngle = 0.26f;
        public const float Cd0 = 0.30f;
        public const float CdInduced = 1.1f;

        /// <summary>Normalize angle to (-PI, PI]</summary>
        public static float NormalizeAngle(float a)
        {
            while (a > (float)Math.PI) a -= 2 * (float)Math.PI;
            while (a <= -(float)Math.PI) a += 2 * (float)Math.PI;
            return a;
        }
    }
}

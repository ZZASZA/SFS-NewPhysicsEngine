using System;

namespace NewPhysicsEngine
{
    /// <summary>Aerodynamic shape category (FAR-style: polar curve selected by shape)</summary>
    public enum AirfoilType
    {
        Wing,        // symmetric wing (NACA 0012 class)
        Cone,        // cone / nose cone
        Blunt,       // blunt body (reentry capsule)
        FlatPlate,   // flat plate (solar panel / fin)
        Slender,     // slender body (rocket fuselage)
    }

    /// <summary>
    /// Airfoil database (ported from the NewPhysics engine; FAR-style aerodynamic core):
    /// precomputed Cl/Cd/Cm polar curves with Catmull-Rom smooth interpolation (C1 continuous).
    /// Data sourced from public literature typical values (NACA airfoils / NASA blunt-cone data / flat plate theory).
    /// </summary>
    public class AirfoilModel
    {
        public readonly AirfoilType Type;
        public readonly string Name;

        private readonly double[] _alpha, _cl, _cd, _cm;

        public readonly double Cm0;        // zero-alpha moment coefficient
        public readonly double CmAlpha;    // per radian (static stability requires < 0)
        public readonly double CmDelta;    // control surface authority
        public readonly double StallAngle;

        private AirfoilModel(AirfoilType type, Func<double, double> clFn, Func<double, double> cdFn,
            double stallAngle, double cm0, double cmAlpha, double cmDelta)
        {
            Type = type;
            Name = type.ToString();
            StallAngle = stallAngle;
            Cm0 = cm0;
            CmAlpha = cmAlpha;
            CmDelta = cmDelta;

            int n = 181;   // 0..90 deg, 0.5 deg steps
            _alpha = new double[n];
            _cl = new double[n];
            _cd = new double[n];
            _cm = new double[n];
            for (int i = 0; i < n; i++)
            {
                double a = i * 0.5 * Math.PI / 180.0;
                _alpha[i] = a;
                _cl[i] = clFn(a);
                _cd[i] = cdFn(a);
                double cm = cm0 + cmAlpha * Math.Min(a, stallAngle);
                if (a > stallAngle)
                {
                    // restoring moment fades out after stall (spin/deep-stall behavior)
                    double fade = Math.Max(0.0, 1.0 - (a - stallAngle) / (Math.PI / 2.0 - stallAngle));
                    cm *= fade * fade;
                }
                _cm[i] = cm;
            }
        }

        public double Cl(double alpha) => Math.Sign(alpha) * Interp(_alpha, _cl, Math.Abs(alpha));
        public double Cd(double alpha) => Interp(_alpha, _cd, Math.Abs(alpha));
        public double Cm(double alpha) => Math.Sign(alpha) * Interp(_alpha, _cm, Math.Abs(alpha));

        private static double Interp(double[] x, double[] y, double xi)
        {
            int n = x.Length;
            if (xi <= x[0]) return y[0];
            if (xi >= x[n - 1]) return y[n - 1];
            int i = (int)(xi / (x[1] - x[0]));
            if (i < 0) i = 0;
            if (i >= n - 1) i = n - 2;
            double t = (xi - x[i]) / (x[i + 1] - x[i]);
            double p0 = y[i > 0 ? i - 1 : i], p1 = y[i], p2 = y[i + 1], p3 = y[i + 2 < n ? i + 2 : i + 1];
            double t2 = t * t, t3 = t2 * t;
            return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3);
        }

        public static AirfoilModel Create(AirfoilType type) => type switch
        {
            AirfoilType.Wing => new AirfoilModel(AirfoilType.Wing,
                a => a < 0.244 ? 2 * Math.PI * a : 1.5 * Math.Max(0.4, 1 - (a - 0.244) / (Math.PI / 2 - 0.244)),
                a => 0.008 + 0.04 * Math.Pow(Math.Min(2 * Math.PI * a, 1.5), 2) + (a > 0.244 ? 0.3 * (a - 0.244) : 0),
                0.244, -0.02, -3.5, 1.2),

            AirfoilType.Cone => new AirfoilModel(AirfoilType.Cone,
                a => a < 0.35 ? 2.0 * a : 0.7 * Math.Max(0.3, 1 - (a - 0.35) / (Math.PI / 2 - 0.35)),
                a => 0.15 + 0.8 * a * a,
                0.35, 0.0, -2.0, 0.6),

            AirfoilType.Blunt => new AirfoilModel(AirfoilType.Blunt,
                a => 0.05 * Math.Sin(2 * a),
                a => 1.2 - 0.4 * Math.Cos(2 * a),
                0.5, 0.0, 0.0, 0.0),

            AirfoilType.FlatPlate => new AirfoilModel(AirfoilType.FlatPlate,
                a => 2 * Math.PI * Math.Sin(a) * Math.Cos(a),
                a => 0.05 + 2 * Math.Sin(a) * Math.Sin(a),
                0.785, 0.0, -2.5, 0.8),

            // SFS rockets as a whole: slender body (FAR-style rocket aerodynamics)
            AirfoilType.Slender => new AirfoilModel(AirfoilType.Slender,
                a => a < 0.31 ? 3.0 * a : 0.95 * Math.Max(0.35, 1 - (a - 0.31) / (Math.PI / 2 - 0.31)),
                a => 0.02 + 0.5 * a * a,
                0.31, 0.0, -3.0, 0.9),

            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
    }

    /// <summary>
    /// Mach compressibility corrections (FAR core: transonic wave drag, supersonic lift loss).
    /// Speed of sound 340 m/s (1:20 SFS atmosphere approximation; a physical constant, not scaled).
    /// </summary>
    public static class MachCorrectionModel
    {
        public static double Mach(double speed) => speed / 340.0;

        /// <summary>Lift factor: transonic x0.75, supersonic holds</summary>
        public static double ClFactor(double mach)
        {
            if (mach < 0.7) return 1.0;
            if (mach < 1.1) return Lerp(1.0, 0.75, (mach - 0.7) / 0.4);
            return 0.75;
        }

        /// <summary>Drag factor: transonic wave-drag peak x3.5, supersonic settles x2.5</summary>
        public static double CdFactor(double mach)
        {
            if (mach < 0.7) return 1.0;
            if (mach < 1.1) return Lerp(1.0, 3.5, (mach - 0.7) / 0.4);
            return Lerp(3.5, 2.5, Math.Min(1.0, (mach - 1.1) / 1.0));
        }

        private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Max(0, Math.Min(1, t));
    }
}

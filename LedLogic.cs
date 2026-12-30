using System;

namespace G923LedPlugin
{
    /// <summary>What the LEDs should show, independent of the wheel model.</summary>
    internal struct LedTarget
    {
        /// <summary>0 = all off, 1 = all on.</summary>
        public double Progress;
        /// <summary>Redline reached.</summary>
        public bool AtRedline;

        public static readonly LedTarget Off = new LedTarget();
    }

    /// <summary>Pure RPM → LED calculations. No SimHub or HID dependencies, so it can be unit tested.</summary>
    internal static class LedLogic
    {
        // Used only when SimHub provides no redline for the current car/gear.
        private const double FALLBACK_START_PCT = 0.65;
        private const double FALLBACK_REDLINE_PCT = 0.95;

        /// <param name="shiftLight1">SimHub CarSettings_RPMShiftLight1: progress (0..1) through the first shift light zone.</param>
        /// <param name="shiftLight2">SimHub CarSettings_RPMShiftLight2: progress (0..1) through the second zone, ending at the redline.</param>
        /// <param name="redlineRpm">SimHub redline for the current car and gear.</param>
        public static LedTarget Compute(double rpm, double maxRpm, double redlineRpm, double shiftLight1, double shiftLight2)
        {
            if (!(maxRpm > 0) || !(rpm > 0)) return LedTarget.Off;

            if (redlineRpm > 0)
            {
                bool atRedline = rpm >= redlineRpm;
                return new LedTarget
                {
                    AtRedline = atRedline,
                    Progress = atRedline ? 1 : (Clamp01(shiftLight1) + Clamp01(shiftLight2)) / 2
                };
            }

            double pct = rpm / maxRpm;
            return new LedTarget
            {
                AtRedline = pct >= FALLBACK_REDLINE_PCT,
                Progress = Clamp01((pct - FALLBACK_START_PCT) / (FALLBACK_REDLINE_PCT - FALLBACK_START_PCT))
            };
        }

        /// <summary>Converts progress to a hardware level; the first LED lights as soon as progress is above 0.</summary>
        public static int ToLevel(double progress, int maxLevel)
        {
            // The small offset stops floating point noise from lighting an extra LED.
            int level = (int)Math.Ceiling(Clamp01(progress) * maxLevel - 1e-9);
            return Math.Max(0, Math.Min(maxLevel, level));
        }

        /// <summary>Time based blink that always starts with the LEDs on.</summary>
        public static bool BlinkOn(long elapsedMs, int halfPeriodMs)
        {
            return elapsedMs / Math.Max(1, halfPeriodMs) % 2 == 0;
        }

        private static double Clamp01(double v)
        {
            if (double.IsNaN(v)) return 0;
            return v < 0 ? 0 : v > 1 ? 1 : v;
        }
    }
}

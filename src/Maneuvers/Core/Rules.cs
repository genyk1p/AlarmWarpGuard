using System;

namespace AlarmWarpGuard.Maneuvers.Core
{
    /// <summary>A maneuver of some ship and what is known of it.</summary>
    public sealed class Planned
    {
        /// <summary>Two times of a maneuver nearer than this are the same maneuver: the save rounds them, seconds.</summary>
        public const double Same = 0.1;

        public uint Ship;
        /// <summary>The time of the maneuver.</summary>
        public double UT;
        /// <summary>m/s.</summary>
        public double DeltaV;
        /// <summary>When the engine has to start; NaN — not known, the ship has not been flown with this maneuver.</summary>
        public double Burn = double.NaN;
        /// <summary>The start is taken from an alarm of the game, which has it from the navball and can be wrong by a day, or belongs to the maneuver as it was before it was changed: enough
        /// to stop the time, not to say that an autopilot is late.</summary>
        public bool Hearsay;

        /// <summary>The player was told that it comes, or an alarm of the game did it.</summary>
        public bool Told;
        /// <summary>«Leave it»: never again.</summary>
        public bool Left;
        /// <summary>Flown, though not deleted.</summary>
        public bool Done;
        /// <summary>A part of it is burnt, or the player was told that an autopilot is late with it. Not in the save: the first is seen anew from the orbit.</summary>
        public bool Begun;
        /// <summary>An alarm of the game that has not gone off yet will stop the time for it.</summary>
        public bool Alarm;

        /// <summary>The start of the burn, or the maneuver itself when the start is not known.</summary>
        public double Start => Burn < UT ? Burn : UT;

        public bool Is(uint ship, double ut) => Ship == ship && Math.Abs(UT - ut) < Same;
    }

    public enum Say
    {
        Nothing,
        /// <summary>The burn starts soon.</summary>
        Soon,
        /// <summary>The maneuver is in the past and was not flown.</summary>
        Missed,
        /// <summary>An autopilot flies it and has not lit the engine, though the burn should run already.</summary>
        Late,
    }

    /// <summary>The player's settings.</summary>
    public struct Wish
    {
        public bool Watch, StopBefore;
        /// <summary>Seconds before the start of the burn.</summary>
        public double Lead;
    }

    /// <summary>When a maneuver is worth a word. Nothing of the game here: the tests go without it.</summary>
    public static class Rules
    {
        /// <summary>A maneuver smaller than this is a mark on the orbit, not a burn; m/s.</summary>
        const double Mark = 0.05;
        /// <summary>An autopilot counts the start of the burn itself, and turns the ship: a word only when it is so late, seconds.</summary>
        public const double Late = 60;

        public static Say Now(Planned m, double now, Wish w)
        {
            if (Silent(m, w)) return Say.Nothing;
            if (m.UT <= now) return Say.Missed;
            return Ahead(m, w) && now >= m.Start - w.Lead ? Say.Soon : Say.Nothing;
        }

        /// <summary>The next moment after <paramref name="now"/> at which the time must stop for it; infinite — none.</summary>
        public static double Next(Planned m, double now, Wish w)
        {
            if (Silent(m, w) || m.UT <= now) return double.PositiveInfinity;
            double soon = m.Start - w.Lead;
            return Ahead(m, w) && soon > now ? soon : m.UT;
        }

        /// <summary>The same for a maneuver an autopilot carries out: all is left to it, unless the burn should have begun and has not. Without a known start of the burn there is nothing
        /// to judge by.</summary>
        public static Say NowFlown(Planned m, double now, Wish w) => Judged(m, w) && now >= m.Burn + Late ? Say.Late : Say.Nothing;

        public static double NextFlown(Planned m, double now, Wish w) => Judged(m, w) && m.Burn + Late > now ? m.Burn + Late : double.PositiveInfinity;

        static bool Judged(Planned m, Wish w) => !Silent(m, w) && !m.Begun && !m.Hearsay && m.Burn < m.UT;

        static bool Silent(Planned m, Wish w) => !w.Watch || m.Left || m.Done || m.DeltaV < Mark;

        static bool Ahead(Planned m, Wish w) => w.StopBefore && !m.Told && !m.Alarm;

        /// <summary>
        /// Whether a maneuver of this delta-v is flown when so much of it is left: 5 % or 1 m/s. Of a correction smaller than 2 m/s half has to be flown: 1 m/s
        /// is left of it before the engine is lit.
        /// </summary>
        public static bool Flown(double deltaV, double left) => deltaV >= Mark && left <= Math.Max(0.05 * deltaV, Math.Min(1, 0.5 * deltaV));

        /// <summary>A start later than the one known by more than this is another burn, seconds: the word before the old one was not about it.</summary>
        const double Another = 30 * 60;

        /// <summary>The flown ship tells the start of its burn; NaN — it cannot, and what was known stays.</summary>
        public static void Known(Planned m, double burn, double now)
        {
            if (double.IsNaN(burn)) return;
            if (burn - m.Burn > Another && burn > now) m.Told = false;
            // the count trembles from frame to frame
            if (!(Math.Abs(burn - m.Burn) < 1)) m.Burn = burn;
            m.Hearsay = false;
        }

        /// <summary>
        /// The start of the burn from the game's «in so many seconds» (ManeuverNode.startBurnIn); NaN — it says nothing: 0 is «not counted», without a working
        /// engine it is infinite.
        /// </summary>
        public static double BurnStart(double now, double startBurnIn, double ut)
        {
            double t = now + startBurnIn;
            return startBurnIn == 0 || double.IsNaN(t) || double.IsInfinity(t) || t > ut + 1 ? double.NaN : t;
        }
    }
}

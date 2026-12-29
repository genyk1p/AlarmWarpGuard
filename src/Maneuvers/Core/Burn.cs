using System;
using System.Collections.Generic;

namespace AlarmWarpGuard.Maneuvers.Core
{
    /// <summary>One stage as the game has counted it.</summary>
    public struct CountedStage
    {
        /// <summary>m/s.</summary>
        public double DeltaV;
        /// <summary>How long it burns, seconds.</summary>
        public double Seconds;
        /// <summary>The time of the last record of its delta-v, seconds from the start of the stage; NaN — there is none.</summary>
        public double Written;

        /// <summary>Where the game gives a stage up, seconds.</summary>
        const double Limit = 100000;

        /// <summary>The game plays the burn of a stage step by step and gives up at 100 000 s («Simulation Time exceeded!»). The delta-v is written down only when a tank or an engine
        /// runs dry, so what was burnt since the last record is missing, usually all of it, while the time is there. A short stage without a record is an empty one: engines run dry that are
        /// still aboard «burn» for one step of 5 s.</summary>
        public bool GivenUp => Seconds >= Limit && !(Written >= Seconds - 1);
    }

    /// <summary>The time a maneuver takes on the engines that are lit now, for when the game's own count says nothing. Tonnes, kN, m/s, seconds. From the author's MechJebTweaks
    /// (BurnTime/Core/BurnMath.cs).</summary>
    public static class Burn
    {
        /// <summary>
        /// Whether the start of the burn the game counts (NavBallBurnVector.CalculateBurnTime) means anything: it goes through the stages in the order they burn until they have given the
        /// part of the delta-v that is to be burnt before the maneuver, and takes the whole time of every stage but the last. Not enough for that part, or a stage given up on the way — it
        /// means nothing.
        /// </summary>
        /// <param name="deltaV">What is to be burnt before the maneuver.</param>
        public static bool Counted(double deltaV, IEnumerable<CountedStage> stages)
        {
            double sum = 0;
            foreach (CountedStage s in stages)
            {
                if (sum + s.DeltaV > deltaV) return true;
                if (s.GivenUp) return false;
                sum += s.DeltaV;
            }
            return false;
        }

        /// <summary>One engine and one of its propellants: how much it takes a second and the tanks it takes it from (any keys, the same for the same tank).</summary>
        public class Draw
        {
            public int Resource;
            public double PerSecond;
            public Dictionary<int, double> Tanks;
        }

        /// <summary>The lit engines together.</summary>
        public struct Lit
        {
            public double Thrust, Flow, FuelSeconds;
        }

        /// <summary>
        /// The start of the burn at <paramref name="ut"/> with <paramref name="share"/> of it before the maneuver (0…1), as the game shares it: by delta-v, not by time. NaN — no engine is
        /// lit, or its propellant is not enough for that share.
        /// </summary>
        public static double Start(double ut, double deltaV, double share, double mass, Lit e)
        {
            if (!(e.Thrust > 0) || !(e.Flow > 0) || !(mass > 0) || Given(e.FuelSeconds, mass, e) < deltaV * share) return double.NaN;
            return ut - Seconds(deltaV * share, mass, e);
        }

        /// <summary>Speed change at constant thrust: t = m/flow·(1 − exp(−Δv/c)), c = F/flow.</summary>
        static double Seconds(double deltaV, double mass, Lit e) => mass / e.Flow * (1 - Math.Exp(-deltaV * e.Flow / e.Thrust));

        /// <summary>The speed the engines give in so many seconds.</summary>
        static double Given(double seconds, double mass, Lit e)
        {
            double burnt = e.Flow * seconds;
            return double.IsInfinity(seconds) || burnt >= mass ? double.PositiveInfinity : e.Thrust / e.Flow * Math.Log(mass / (mass - burnt));
        }

        /// <summary>The time until the first of the propellants runs out. Engines whose tanks overlap drink from one pool, engines of side boosters each from their own.</summary>
        public static double FuelSeconds(List<Draw> draws)
        {
            double least = double.PositiveInfinity;
            var left = new List<Draw>(draws);
            while (left.Count > 0)
            {
                Draw first = left[left.Count - 1];
                left.RemoveAt(left.Count - 1);
                double perSecond = first.PerSecond;
                var pool = new Dictionary<int, double>(first.Tanks);
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    for (int i = left.Count - 1; i >= 0; i--)
                    {
                        Draw d = left[i];
                        if (d.Resource != first.Resource || !Overlap(pool, d.Tanks)) continue;
                        perSecond += d.PerSecond;
                        foreach (KeyValuePair<int, double> tank in d.Tanks) pool[tank.Key] = tank.Value;
                        left.RemoveAt(i);
                        grew = true;
                    }
                }
                if (perSecond <= 0) continue;
                double amount = 0;
                foreach (double a in pool.Values) amount += a;
                least = Math.Min(least, amount / perSecond);
            }
            return least;
        }

        static bool Overlap(Dictionary<int, double> a, Dictionary<int, double> b)
        {
            if (a.Count > b.Count) (a, b) = (b, a);
            foreach (int key in a.Keys)
                if (b.ContainsKey(key)) return true;
            return false;
        }
    }
}

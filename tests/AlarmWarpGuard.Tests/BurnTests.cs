using System;
using System.Collections.Generic;
using AlarmWarpGuard.Maneuvers.Core;
using NUnit.Framework;

namespace AlarmWarpGuard.Tests
{
    public class BurnTests
    {
        static CountedStage Whole(double deltaV, double seconds) => new CountedStage { DeltaV = deltaV, Seconds = seconds, Written = seconds };
        /// <summary>As the game leaves the player's probe «наука_6_эдна»: 130 000 s of xenon, the count stopped at 100 005 s, nothing written down.</summary>
        static readonly CountedStage Thrown = new CountedStage { DeltaV = 0, Seconds = 100005, Written = double.NaN };

        [Test]
        public void The_count_of_the_game_is_good_when_it_reaches_the_maneuver()
        {
            Assert.That(Burn.Counted(500, new[] { Whole(1000, 60) }), Is.True);
            Assert.That(Burn.Counted(1500, new[] { Whole(1000, 60), Whole(1000, 90) }), Is.True);
            Assert.That(Burn.Counted(2500, new[] { Whole(1000, 60), Whole(1000, 90) }), Is.False, "not enough delta-v");
            Assert.That(Burn.Counted(10, new CountedStage[0]), Is.False);
            Assert.That(Burn.Counted(10, new[] { Whole(double.NaN, 60) }), Is.False);
        }

        [Test]
        public void A_stage_given_up_spoils_it_only_when_its_whole_time_is_taken()
        {
            Assert.That(Burn.Counted(34, new[] { Thrown }), Is.False);
            Assert.That(Burn.Counted(34, new[] { Thrown, Whole(1000, 60) }), Is.False, "the next stage has enough, but a day is added before it");
            // a side tank ran dry and was written down, the rest was not
            var part = new CountedStage { DeltaV = 800, Seconds = 100005, Written = 40000 };
            Assert.That(Burn.Counted(34, new[] { part }), Is.True);
            Assert.That(Burn.Counted(900, new[] { part, Whole(1000, 60) }), Is.False);
            // a stage of the same length counted to the end (Homestead's correction)
            Assert.That(Burn.Counted(34, new[] { Whole(20649, 130233) }), Is.True);
            Assert.That(Burn.Counted(21000, new[] { Whole(20649, 130233), Whole(1000, 60) }), Is.True);
        }

        [Test]
        public void An_empty_stage_is_not_given_up()
        {
            var empty = new CountedStage { Written = double.NaN };
            Assert.That(Burn.Counted(34, new[] { empty, Whole(1000, 60) }), Is.True);
            // engines run dry that are still aboard: one step of the count, nothing written down
            var dry = new CountedStage { Seconds = 5, Written = double.NaN };
            Assert.That(Burn.Counted(34, new[] { dry, Whole(1000, 60) }), Is.True);
        }

        /// <summary>«наука_6_эдна»: 2 kN, 4200 s, 16.039 t with 6.324 t of xenon, a maneuver of 34 m/s.</summary>
        static Burn.Lit Two()
        {
            double flow = 2 / (4200 * 9.80665);
            return new Burn.Lit { Thrust = 2, Flow = flow, FuelSeconds = 6.324 / flow };
        }

        [Test]
        public void The_start_by_the_lit_engines()
        {
            Assert.That(1000 - Burn.Start(1000, 34, 0.5, 16.039, Two()), Is.EqualTo(136.3).Within(0.2));
            Assert.That(1000 - Burn.Start(1000, 34, 1, 16.039, Two()), Is.EqualTo(272.5).Within(0.3));
            Assert.That(Burn.Start(1000, 34, 0, 16.039, Two()), Is.EqualTo(1000));
        }

        [Test]
        public void No_engine_or_not_enough_propellant_gives_no_start()
        {
            Assert.That(double.IsNaN(Burn.Start(1000, 34, 0.5, 16, new Burn.Lit())), Is.True);
            Assert.That(double.IsNaN(Burn.Start(1000, 20600, 1, 16.039, Two())), Is.False);
            Assert.That(double.IsNaN(Burn.Start(1000, 20700, 1, 16.039, Two())), Is.True);
            Assert.That(double.IsNaN(Burn.Start(1000, 20700, 0.5, 16.039, Two())), Is.False, "enough for the half before the maneuver: its start is right");
            Burn.Lit charge = Two();
            charge.FuelSeconds = double.PositiveInfinity;
            Assert.That(double.IsNaN(Burn.Start(1000, 20700, 1, 16.039, charge)), Is.False);
        }

        static Burn.Draw D(double perSecond, params (int key, double amount)[] tanks)
        {
            var d = new Burn.Draw { Resource = 1, PerSecond = perSecond, Tanks = new Dictionary<int, double>() };
            foreach (var t in tanks) d.Tanks[t.key] = t.amount;
            return d;
        }

        [Test]
        public void Engines_on_one_tank_share_it_and_the_first_dry_one_ends_the_count()
        {
            Assert.That(Burn.FuelSeconds(new List<Burn.Draw> { D(1, (1, 100)), D(1, (1, 100)) }), Is.EqualTo(50));
            Assert.That(Burn.FuelSeconds(new List<Burn.Draw> { D(1, (1, 100)), D(1, (2, 300)) }), Is.EqualTo(100));
            Assert.That(Burn.FuelSeconds(new List<Burn.Draw>()), Is.EqualTo(double.PositiveInfinity));
        }
    }
}

using AlarmWarpGuard.Maneuvers.Core;
using NUnit.Framework;

namespace AlarmWarpGuard.Tests
{
    public class RulesTests
    {
        static readonly Wish W = new Wish { Watch = true, StopBefore = true, Lead = 180 };

        /// <summary>The probe of the task: 2887 m/s, the engine runs 2 h 20 min and starts 72 minutes before the maneuver.</summary>
        static Planned Long() => new Planned { Ship = 7, UT = 100000, DeltaV = 2887, Burn = 100000 - 72 * 60 };

        [Test]
        public void The_stop_is_counted_from_the_start_of_the_burn()
        {
            Planned m = Long();
            double stop = 100000 - 72 * 60 - 180;
            Assert.That(Rules.Next(m, 0, W), Is.EqualTo(stop));
            Assert.That(Rules.Now(m, stop - 1, W), Is.EqualTo(Say.Nothing));
            Assert.That(Rules.Now(m, stop, W), Is.EqualTo(Say.Soon));
            Assert.That(Rules.Now(m, 100000 - 60, W), Is.EqualTo(Say.Soon), "loaded in the middle: told once all the same");
        }

        [Test]
        public void An_autopilot_is_left_alone_until_it_is_a_minute_late()
        {
            Planned m = Long();
            Assert.That(Rules.NowFlown(m, m.Burn - 100, W), Is.EqualTo(Say.Nothing), "three minutes before is its own business");
            Assert.That(Rules.NowFlown(m, m.Burn + 59, W), Is.EqualTo(Say.Nothing));
            Assert.That(Rules.NowFlown(m, m.Burn + 60, W), Is.EqualTo(Say.Late));
            Assert.That(Rules.NextFlown(m, 0, W), Is.EqualTo(m.Burn + 60));
            m.Told = true;
            Assert.That(Rules.NowFlown(m, m.Burn + 60, W), Is.EqualTo(Say.Late), "the word before the burn was about something else");
            m.Begun = true;
            Assert.That(Rules.NowFlown(m, m.UT + 1, W), Is.EqualTo(Say.Nothing), "the engine was lit, or it is told already");
            Assert.That(double.IsPositiveInfinity(Rules.NextFlown(m, 0, W)), Is.True);
            var unknown = new Planned { UT = 1000, DeltaV = 10 };
            Assert.That(Rules.NowFlown(unknown, 2000, W), Is.EqualTo(Say.Nothing), "the start of the burn is not known");
        }

        [Test]
        public void Without_the_start_of_the_burn_from_the_maneuver_itself()
        {
            var m = new Planned { UT = 1000, DeltaV = 10 };
            Assert.That(m.Start, Is.EqualTo(1000));
            Assert.That(Rules.Next(m, 0, W), Is.EqualTo(820));
        }

        [Test]
        public void Told_once_then_silent_until_it_is_missed()
        {
            Planned m = Long();
            m.Told = true;
            Assert.That(Rules.Now(m, 99000, W), Is.EqualTo(Say.Nothing));
            Assert.That(Rules.Next(m, 99000, W), Is.EqualTo(100000));
            Assert.That(Rules.Now(m, 100000, W), Is.EqualTo(Say.Missed));
            Assert.That(double.IsPositiveInfinity(Rules.Next(m, 100000, W)), Is.True);
        }

        [Test]
        public void Left_or_flown_or_empty_is_never_spoken_of()
        {
            foreach (Planned m in new[] { new Planned { UT = 1000, DeltaV = 9, Left = true }, new Planned { UT = 1000, DeltaV = 9, Done = true }, new Planned { UT = 1000, DeltaV = 0 } })
                foreach (double now in new[] { 0.0, 900, 2000 })
                {
                    Assert.That(Rules.Now(m, now, W), Is.EqualTo(Say.Nothing));
                    Assert.That(double.IsPositiveInfinity(Rules.Next(m, now, W)), Is.True);
                }
        }

        [Test]
        public void An_alarm_of_the_game_does_the_early_stop_but_a_missed_maneuver_is_told()
        {
            Planned m = Long();
            m.Alarm = true;
            Assert.That(Rules.Now(m, 99999, W), Is.EqualTo(Say.Nothing));
            Assert.That(Rules.Next(m, 0, W), Is.EqualTo(100000));
            Assert.That(Rules.Now(m, 100001, W), Is.EqualTo(Say.Missed));
        }

        [Test]
        public void The_settings()
        {
            Planned m = Long();
            var late = new Wish { Watch = true, Lead = 180 };
            Assert.That(Rules.Next(m, 0, late), Is.EqualTo(100000));
            Assert.That(Rules.Now(m, 99999, late), Is.EqualTo(Say.Nothing));
            Assert.That(Rules.Now(m, 100000, late), Is.EqualTo(Say.Missed));
            var off = new Wish { StopBefore = true, Lead = 180 };
            Assert.That(Rules.Now(m, 200000, off), Is.EqualTo(Say.Nothing));
            Assert.That(double.IsPositiveInfinity(Rules.Next(m, 0, off)), Is.True);
        }

        [TestCase(1000, 1000, false)]
        [TestCase(1000, 60, false)]
        [TestCase(1000, 50, true)]
        [TestCase(10, 1.1, false)]
        [TestCase(10, 0.9, true)]
        [TestCase(0.6, 0.6, false, TestName = "a tiny correction is not flown before the engine is lit")]
        [TestCase(0.6, 0.3, true)]
        [TestCase(0, 0, false, TestName = "a maneuver just set, still without a delta-v, is not flown")]
        public void Flown(double deltaV, double left, bool flown) => Assert.That(Rules.Flown(deltaV, left), Is.EqualTo(flown));

        [Test]
        public void The_games_count_of_the_burn()
        {
            Assert.That(Rules.BurnStart(1000, 500, 2000), Is.EqualTo(1500));
            Assert.That(Rules.BurnStart(1000, -50, 2000), Is.EqualTo(950), "already begun");
            Assert.That(double.IsNaN(Rules.BurnStart(1000, 0, 2000)), Is.True, "not counted");
            Assert.That(double.IsNaN(Rules.BurnStart(1000, double.NegativeInfinity, 2000)), Is.True, "no engine");
            Assert.That(double.IsNaN(Rules.BurnStart(1000, 1500, 2000)), Is.True, "after the maneuver: an old number");
        }

        [Test]
        public void The_start_told_by_the_flown_ship_replaces_what_was_known()
        {
            Planned m = Long();
            double was = m.Burn;
            Rules.Known(m, double.NaN, 0);
            Assert.That(m.Burn, Is.EqualTo(was), "the engines are off: what was known stays");
            m.Told = true;
            Rules.Known(m, was + 60, 0);
            Assert.That(m.Burn, Is.EqualTo(was + 60));
            Assert.That(m.Told, Is.True, "the same burn, a little later");
            m.Burn = was - 86400;
            Rules.Known(m, was, was - 80000);
            Assert.That(m.Told, Is.False, "the word was about a start that was wrong by a day");
            m.Told = true;
            m.Burn = was - 86400;
            Rules.Known(m, was, was + 10);
            Assert.That(m.Told, Is.True, "the burn should run already");
        }

        [Test]
        public void An_autopilot_is_not_blamed_by_hearsay()
        {
            Planned m = Long();
            m.Hearsay = true;
            Assert.That(Rules.NowFlown(m, m.Burn + 600, W), Is.EqualTo(Say.Nothing));
            Assert.That(double.IsPositiveInfinity(Rules.NextFlown(m, 0, W)), Is.True);
            Assert.That(Rules.Now(m, m.Burn, W), Is.EqualTo(Say.Soon), "the time still stops before it");
            Rules.Known(m, m.Burn, 0);
            Assert.That(Rules.NowFlown(m, m.Burn + 600, W), Is.EqualTo(Say.Late));
        }

        [Test]
        public void The_same_maneuver_after_the_save_has_rounded_it()
        {
            var m = new Planned { Ship = 7, UT = 156079346.368222 };
            Assert.That(m.Is(7, 156079346.36822253), Is.True);
            Assert.That(m.Is(8, 156079346.36822253), Is.False);
            Assert.That(m.Is(7, 156079347.4), Is.False);
        }
    }
}

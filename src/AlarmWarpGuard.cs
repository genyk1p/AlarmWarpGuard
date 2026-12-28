using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AlarmWarpGuard
{
    /// <summary>
    /// The stock alarm clock lowers the warp before an alarm that stops it (KillWarp, PauseGame) only in the last
    /// <c>rate × 1,2</c> seconds of game time — about 1,2 s of real time — and one step at a time: a smooth step waits until
    /// <c>Planetarium.TimeScale</c> has come down to the new rate, and the «drop at once» test (<c>WarpTransitionCalculator.UTToRateTimesOne</c>)
    /// counts from the new index while the time still runs at the old rate — from ×100 000 it may come late
    /// (AlarmClockScenario.HandleWarpActions). The overshoot of todo/alarm-soi-warp-overshoot.md had another cause, the alarm
    /// moved away by the patched conics (<see cref="HoldPassed"/>); this guard keeps the lowering early and in time whatever
    /// the stock code does. Every frame in every scene
    /// with warp: the nearest such alarm ahead (not fired) — the rate on rails is brought down at once to the highest one that
    /// needs at least <see cref="LeadSeconds"/> of real time to reach it, then lower again as it comes nearer; with Homestead
    /// installed — at the pace of its autopauses instead (<see cref="HomesteadPace"/>). The physics warp (×4 at most) is left
    /// alone. A maneuver of any ship is such a moment too (<see cref="Maneuvers.ManeuverWatch"/>).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class Guard : MonoBehaviour
    {
        /// <summary>Real seconds the time at the rate kept must need to reach the alarm (without Homestead's pace).</summary>
        public const double LeadSeconds = 2.0;

        /// <summary>The warp lowered before an alarm (this class); off — as in the stock game. MCP: compare.</summary>
        public static bool Enabled = true;

        /// <summary>An orbit alarm kept from moving later in warp and once passed (<see cref="HoldPassed"/>); off — as in the stock
        /// game. MCP: compare, each fix on its own.</summary>
        public static bool Hold = true;

        /// <summary>MCP: a line in KSP.log each frame the warp is on rails within <see cref="TraceSeconds"/> real seconds of an
        /// alarm that stops it (the rate, the time scale, the alarm, the vessel's patch) — to see what the stock code does.</summary>
        public static bool Trace;

        public const double TraceSeconds = 4.0;

        static PropertyInfo _toOne;
        static bool _toOneLooked;
        bool _failed;
        readonly HashSet<string> _said = new HashSet<string>();

        /// <summary>The last <see cref="Step"/> ran through (<see cref="StockLowering"/> leaves the lowering to the guard only then).</summary>
        internal static bool StepOk;

        void Update()
        {
            try
            {
                Step();
                _failed = false;
                StepOk = true;
            }
            catch (Exception e)
            {
                StepOk = false;
                // said once until a frame works again
                if (!_failed) Log.Error("the guard failed — the stock alarm clock alone lowers the warp now: " + e);
                _failed = true;
            }
        }

        void OnDestroy() => StepOk = false;   // a scene change: until the next scene's guard has run, the stock lowering

        void Step()
        {
            var tw = TimeWarp.fetch;
            var scenario = AlarmClockScenario.Instance;
            if (tw == null || scenario == null || scenario.alarms == null || tw.warpRates == null || tw.warpRates.Length == 0)
                return;
            double now = Planetarium.GetUniversalTime();
            AlarmTypeBase next = null;
            // the nearest moment to stop at: an alarm, or a maneuver when it comes first
            double left = double.MaxValue;
            foreach (var a in scenario.alarms.Values)
            {
                if (a == null || a.Triggered || !(a.HaltWarp || a.PauseGame)) continue;
                double t = a.ut - now;
                if (t > 0 && t < left)
                {
                    left = t;
                    next = a;
                }
            }
            if (Trace && next != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH && left < Math.Max(TimeWarp.CurrentRate, Planetarium.TimeScale) * TraceSeconds)
                TraceLine(tw, next, left, now);
            string name = next?.title, id = next?.Id.ToString(CultureInfo.InvariantCulture);
            double maneuver = Maneuvers.ManeuverWatch.NextStop;
            bool first = maneuver > now && maneuver - now < left;
            if (first)
            {
                left = maneuver - now;
                name = id = Maneuvers.ManeuverWatch.NextName;
            }
            if (name == null || TimeWarp.WarpMode != TimeWarp.Modes.HIGH || !Enabled) return;
            // the stock «warp to» (a node, Ap, Pe, a point of the map) heading for a moment before the alarm stops there itself:
            // taken over, it would be cancelled and the vessel would pass its target
            if (AutoWarpEngaged(tw) && tw.warpToUT <= now + left) return;

            // never higher than the rate set (the player stepping down must not be pushed back up); the time may still run
            // faster than that rate while the game lowers it smoothly — also at ×1 just after a stop
            int from = tw.current_rate_index;
            int pace = HomesteadPace.Index(tw.warpRates, from, left, out int faster);
            if (pace >= 0)
            {
                // with Homestead's pace the stock lowering is off (StockLowering): this guard alone must keep a rate one frame
                // cannot carry past the alarm — whatever Homestead's rule answers (a larger N, a changed rule)
                int floor = FrameSafeIndex(tw.warpRates, left);
                if (pace > floor)
                {
                    if (_said.Add("frame-floor"))
                        Log.Warning($"Homestead's pace kept ×{tw.warpRates[pace]} with {left.ToString("0.0", CultureInfo.InvariantCulture)} s " +
                                    $"left, a frame of up to {Time.maximumDeltaTime.ToString("0.00", CultureInfo.InvariantCulture)} s could pass " +
                                    $"the alarm — lowered to ×{tw.warpRates[floor]} (said once a scene)");
                    pace = floor;
                }
            }
            int target = Math.Min(pace >= 0 ? pace : SafeIndex(tw.warpRates, left), from);
            if (target == from && Planetarium.TimeScale <= tw.warpRates[target] * 1.001) return;
            double scale = Planetarium.TimeScale;
            tw.CancelAutoWarp();
            TimeWarp.SetRate(target, true);
            if (target == 0 && first) Maneuvers.ManeuverWatch.BroughtTo = maneuver;
            string key = id + "|" + target;
            if (_said.Add(key))
                Log.Info($"«{name}» in {left.ToString("0", CultureInfo.InvariantCulture)} s: warp ×{tw.warpRates[from]} (time ×" +
                         $"{scale.ToString("0", CultureInfo.InvariantCulture)}) → ×{tw.warpRates[target]}" +
                         (pace >= 0 ? $" (Homestead pace, faster by {faster})" : $" ({LeadSeconds} s of real time ahead)"));
        }

        static AccessTools.FieldRef<TimeWarp, bool> _autoWarp;
        static bool _autoWarpLooked;

        /// <summary>Whether the stock «warp to» runs (TimeWarp.autoWarpEngaged, private); unknown — false (logged once): the guard
        /// then lowers the warp before an alarm even when the «warp to» target comes first.</summary>
        internal static bool AutoWarpEngaged(TimeWarp tw)
        {
            if (!_autoWarpLooked)
            {
                _autoWarpLooked = true;
                try
                {
                    _autoWarp = AccessTools.FieldRefAccess<TimeWarp, bool>("autoWarpEngaged");
                }
                catch (Exception e)
                {
                    Log.Warning("TimeWarp.autoWarpEngaged not found — a stock «warp to» ahead of an alarm may be cancelled: " + e.Message);
                }
            }
            return _autoWarp != null && _autoWarp(tw);
        }

        /// <summary>The highest rate index that needs at least <see cref="LeadSeconds"/> of real time for <paramref name="left"/>
        /// seconds of game time; 0 — ×1.</summary>
        internal static int SafeIndex(float[] rates, double left)
        {
            int i = rates.Length - 1;
            while (i > 0 && rates[i] * LeadSeconds > left) i--;
            return i;
        }

        /// <summary>The highest rate index at which two of the longest frames (Time.maximumDeltaTime — the game's «Max Physics
        /// Delta-Time») stay short of <paramref name="left"/> game seconds: below it one frame could jump over the alarm. Only a
        /// floor under Homestead's pace; at the player's 0.04 s it never bites (N = 5: ×100 000 kept to 12 233 s, two frames are
        /// 8000 s; ×5 to 0.6 s, two frames 0.4 s).</summary>
        internal static int FrameSafeIndex(float[] rates, double left)
        {
            double dt = Math.Max(Time.maximumDeltaTime, 0.02);
            int i = rates.Length - 1;
            while (i > 0 && rates[i] * dt * 2 >= left) i--;
            return i;
        }

        void TraceLine(TimeWarp tw, AlarmTypeBase alarm, double left, double now)
        {
            if (!_toOneLooked)
            {
                _toOneLooked = true;
                _toOne = typeof(TimeWarp).Assembly.GetType("WarpTransitionCalculator")?
                    .GetProperty("UTToRateTimesOne", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            }
            double toOne = _toOne != null ? Convert.ToDouble(_toOne.GetValue(null, null)) : double.NaN;
            var orbit = FlightGlobals.ActiveVessel?.orbit;
            var c = CultureInfo.InvariantCulture;
            Log.Info($"trace f={Time.frameCount} rt={Time.realtimeSinceStartup.ToString("0.000", c)} ut={now.ToString("0.00", c)} " +
                     $"idx={tw.current_rate_index} rate={TimeWarp.CurrentRate.ToString("0", c)} pace={HomesteadPace.Describe()} " +
                     $"scale={Planetarium.TimeScale.ToString("0", c)} tgt={tw.tgt_rate.ToString("0", c)} alarm={alarm.Id} " +
                     $"ut_alarm={alarm.ut.ToString("0.00", c)} left={left.ToString("0.0", c)} toOne={toOne.ToString("0.0", c)} " +
                     $"patch={orbit?.patchEndTransition} endUT={(orbit != null ? orbit.EndUT.ToString("0.00", c) : "-")} enabled={Enabled}");
        }
    }

    /// <summary>
    /// With Homestead installed, the warp comes down before an alarm at the pace of Homestead's autopauses
    /// (todo/alarm-warp-guard-pace-tz.md, player's word 2026-11-27): its rule (<c>Homestead.Autopause.Core.WarpLimit.MaxIndex</c> —
    /// the stock alarm clock's lead divided by «faster by N») with its setting N read live each frame
    /// (<c>Homestead.Autopause.Autopauses.WarpFaster</c>: changed in its window, the next alarm takes it). Found by reflection, so
    /// each mod builds and runs without the other; Homestead not there, its rule not found or failing — the 0.1.0 pace
    /// (<see cref="Guard.LeadSeconds"/>), one line in the log.
    /// </summary>
    public static class HomesteadPace
    {
        /// <summary>Where the rule and the setting are looked for (fields, not constants: MCP may point them elsewhere and call
        /// <see cref="Reload"/> to see the «not found» path).</summary>
        public static string RulesType = "Homestead.Autopause.Core.WarpLimit", SettingType = "Homestead.Autopause.Autopauses";

        /// <summary>MCP: off — the 0.1.0 pace with Homestead installed too (compare).</summary>
        public static bool Use = true;

        static Func<IList<float>, int, double, double, int> _maxIndex;
        static Func<int> _faster;
        static bool _looked;

        /// <summary>Homestead's rule is used now (found, not failed, not switched off).</summary>
        internal static bool Active
        {
            get
            {
                if (!Use) return false;
                Look();
                return _maxIndex != null && _faster != null;
            }
        }

        /// <summary>The rate index by Homestead's rule for an alarm <paramref name="left"/> game seconds ahead, not above
        /// <paramref name="current"/>; -1 — not available (the caller takes the 0.1.0 pace). <paramref name="faster"/> — N used.</summary>
        internal static int Index(float[] rates, int current, double left, out int faster)
        {
            faster = 0;
            if (!Use) return -1;
            Look();
            if (_maxIndex == null || _faster == null) return -1;
            try
            {
                faster = _faster();
                return _maxIndex(rates, current, left, faster);
            }
            catch (Exception e)
            {
                // said once: from now on the 0.1.0 pace (Reload tries again)
                _maxIndex = null;
                _faster = null;
                Log.Warning($"Homestead's warp-down rule failed — the {Guard.LeadSeconds} s pace of AlarmWarpGuard from now on: " + e);
                return -1;
            }
        }

        /// <summary>For the trace: «homestead N=5», «own» (not found or off).</summary>
        internal static string Describe()
        {
            if (!Use || _maxIndex == null || _faster == null) return "own";
            try
            {
                return "homestead N=" + _faster();
            }
            catch
            {
                return "homestead N=?";
            }
        }

        /// <summary>MCP: look for Homestead again (after <see cref="RulesType"/> / <see cref="SettingType"/> changed); the found
        /// state — true when its rule is used.</summary>
        public static bool Reload()
        {
            _looked = false;
            _maxIndex = null;
            _faster = null;
            Look();
            return _maxIndex != null && _faster != null;
        }

        /// <summary>Once (the loader at the main menu, else the first alarm): the two members, one line in the log either way.</summary>
        internal static void Look()
        {
            if (_looked) return;
            _looked = true;
            try
            {
                Type rules = null, setting = null;
                foreach (var loaded in AssemblyLoader.loadedAssemblies)
                {
                    var asm = loaded?.assembly;
                    if (asm == null) continue;
                    rules = rules ?? asm.GetType(RulesType, false);
                    setting = setting ?? asm.GetType(SettingType, false);
                }
                if (rules == null && setting == null)
                {
                    Log.Info($"Homestead not installed: the warp comes down {Guard.LeadSeconds} s of real time ahead of an alarm");
                    return;
                }
                var method = rules?.GetMethod("MaxIndex", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(IList<float>), typeof(int), typeof(double), typeof(double) }, null);
                var getter = setting?.GetProperty("WarpFaster", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod();
                if (method == null || method.ReturnType != typeof(int) || getter == null || getter.ReturnType != typeof(int))
                {
                    Log.Warning($"Homestead is installed, but its warp-down rule is not found ({RulesType}.MaxIndex, {SettingType}.WarpFaster) — " +
                                $"the warp comes down {Guard.LeadSeconds} s of real time ahead of an alarm");
                    return;
                }
                _maxIndex = (Func<IList<float>, int, double, double, int>)Delegate.CreateDelegate(
                    typeof(Func<IList<float>, int, double, double, int>), method);
                _faster = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), getter);
                Log.Info($"Homestead found: the warp comes down ahead of an alarm at the pace of its autopauses (faster by N — now " +
                         $"{_faster()}; a loaded game's own setting is read live at each alarm)");
            }
            catch (Exception e)
            {
                _maxIndex = null;
                _faster = null;
                Log.Warning($"looking for Homestead's warp-down rule failed — the warp comes down {Guard.LeadSeconds} s of real time ahead " +
                            "of an alarm: " + e);
            }
        }
    }

    /// <summary>
    /// The stock alarm clock's own lowering (AlarmClockScenario.HandleWarpActions, every alarm that stops the warp, every frame):
    /// one step down once the alarm is within <c>rate × 1,2</c> game seconds — 1,2 s of real time at the rate it leaves, so each
    /// of the three ×10 steps at the top then lasts ~10 s (measured on the save of todo/alarm-warp-guard-pace-tz.md: ×100 000 →
    /// ×10 000 at 117 868 s, ×1000 at 11 668 s, ×100 at 1168 s, ~35 s in all). Homestead's pace keeps ×100 000 until the
    /// stock lead ÷ N (12 233 s at N = 5) and must come first: with it, on rails, the stock lowering is skipped and the guard
    /// alone brings the warp down. The alarm itself still fires, kills the warp or pauses as in the stock game (that is
    /// <c>TriggerAlarm</c>, before this method); the physics warp, the 0.1.0 pace (which comes before the stock one at every
    /// step) and <see cref="Guard.Enabled"/> off keep the stock lowering.
    /// </summary>
    static class StockLowering
    {
        static bool _said, _failed;

        /// <summary>AlarmClockScenario.warpAffectStartTime (private): with the indicator below, how long the alarm clock's button
        /// shows «the warp is being changed»; null — not found, the indicator alone (it then goes out at its first check).</summary>
        static AccessTools.FieldRef<AlarmClockScenario, DateTime> _indicatorStart;
        static bool _indicatorLooked;

        internal static bool Prefix(AlarmClockScenario __instance, AlarmTypeBase alarm, double currentUT, double utSecondsTillNextUpdate)
        {
            try
            {
                // a guard whose last Update threw (or that has not run in this scene yet) brings nothing down: the stock lowering
                // then stays. Unity does not order this Update and the guard's, so the first frame of a failure may have neither —
                // a gap of one frame; the frame floor in Guard.Step keeps a frame from carrying past the alarm.
                if (!Guard.Enabled || !Guard.StepOk || TimeWarp.WarpMode != TimeWarp.Modes.HIGH || !HomesteadPace.Active) return true;
                if (!_said)
                {
                    _said = true;
                    Log.Info("Homestead's pace: the stock alarm clock's step-by-step lowering is left to the guard (said once)");
                }
                // the stock method's first lines, kept: the alarm clock's button shows that an alarm is changing the warp
                if (alarm != null && currentUT + utSecondsTillNextUpdate * __instance.warpChangeTimeSafteyMultiplier > alarm.ut)
                {
                    if (!_indicatorLooked)
                    {
                        _indicatorLooked = true;
                        try
                        {
                            _indicatorStart = AccessTools.FieldRefAccess<AlarmClockScenario, DateTime>("warpAffectStartTime");
                        }
                        catch (Exception e)
                        {
                            Log.Warning("AlarmClockScenario.warpAffectStartTime not found — the alarm clock's «warp changed» sign may blink: " + e.Message);
                        }
                    }
                    __instance.WarpAffectIndicator = true;
                    if (_indicatorStart != null) _indicatorStart(__instance) = KSPUtil.SystemDateTime.DateTimeNow();
                }
                return false;
            }
            catch (Exception e)
            {
                if (!_failed) Log.Error("deciding on the stock lowering failed — it runs as in the stock game: " + e);
                _failed = true;
                return true;
            }
        }
    }

    /// <summary>
    /// The alarm of an orbit's event (SOI change, apoapsis, periapsis: AlarmTypeFlightNodeBase) takes the event's time anew each
    /// frame from the vessel's current patch, and two things move it on instead of letting it fire:
    /// - at high warp the patched conics may lose an encounter for a while (the save of todo/alarm-soi-warp-overshoot.md: at
    ///   ×100 000, 185 000 s before the SOI entry, the patch turned FINAL for about a hundred frames): the alarm jumps to the end
    ///   of the orbit, nothing lowers the warp, the vessel enters the SOI at ×100 000 and the alarm lands on the SOI's exit;
    /// - the time jumped over the alarm in one step of warp: the vessel is on the next patch already.
    /// Here an alarm seen ahead keeps its time once that time has passed — it fires then, late if it must; and an SOI alarm keeps
    /// it while the warp runs on rails and the vessel's patch shows no SOI change at all (the lost encounter: the patch FINAL or
    /// an orbit around). An encounter the solver does report, later than before, is followed — an orbit may change on rails
    /// (KSPIE's persistent thrust perturbs it), as it may at ×1 or in physics warp; so are apoapsis and periapsis (they come
    /// from the current patch alone, the lost encounter does not move them). The kept time goes into the alarm's saved node
    /// time too, so a scene change does not bring the lost one back.
    /// </summary>
    static class HoldPassed
    {
        /// <summary>Alarms seen ahead of the time this session (only these are held: a fresh or loaded one is never pulled back).</summary>
        static readonly HashSet<uint> Ahead = new HashSet<uint>();
        /// <summary>One line per hold (an alarm and the time it keeps).</summary>
        static readonly HashSet<string> Said = new HashSet<string>();

        internal static void Prefix(AlarmTypeFlightNodeBase __instance, out double __state) => __state = __instance.ut;

        internal static void Postfix(AlarmTypeFlightNodeBase __instance, double __state)
        {
            try
            {
                if (__instance.Triggered) return;
                double now = Planetarium.GetUniversalTime();
                uint id = __instance.Id;
                // on rails also while the time still slows down from a high rate (the index is 0 already)
                bool onRails = TimeWarp.fetch != null && TimeWarp.WarpMode == TimeWarp.Modes.HIGH
                               && (TimeWarp.CurrentRateIndex > 0 || Planetarium.TimeScale > 1.001);
                bool passed = __state <= now;
                bool lost = __instance is AlarmTypeSOI && onRails && NoTransition(__instance);
                // the stock time of an event wanders by a fraction of a second frame to frame: that is let through
                if (Guard.Hold && __instance.ut > __state + Jitter && Ahead.Contains(id) && (passed || lost))
                {
                    if (Said.Add(id + "|" + __state.ToString("R", CultureInfo.InvariantCulture)))
                        Log.Info($"«{__instance.title}»: its event moved from {__state.ToString("0.00", CultureInfo.InvariantCulture)} to " +
                                 $"{__instance.ut.ToString("0.00", CultureInfo.InvariantCulture)} " +
                                 (passed ? "after its time passed in one step of warp — fires now"
                                         : "in warp on rails with no SOI change on the patch (the encounter lost) — the time is kept"));
                    __instance.ut = __state;
                    // the node time is what the save keeps and what ut is made of again (another scene, another vessel)
                    if (NodeUT != null) NodeUT(__instance) = __state + __instance.marginEntry;
                    return;
                }
                if (__instance.ut > now) Ahead.Add(id);
            }
            catch (Exception e)
            {
                // called every frame: said once
                if (!_failed) Log.Error("holding an orbit alarm failed — it moves as in the stock game: " + e);
                _failed = true;
            }
        }

        /// <summary>A later time by less than this, s, is the stock one's wandering, not a lost event.</summary>
        const double Jitter = 1.0;

        /// <summary>The vessel's current patch is a whole orbit with nothing after it (FINAL — the encounter lost by the solver, as
        /// measured); a maneuver or an impact ending it is followed as in the stock game.</summary>
        static bool NoTransition(AlarmTypeFlightNodeBase alarm) =>
            alarm.Vessel?.orbit?.patchEndTransition == Orbit.PatchTransitionType.FINAL;

        /// <summary>AlarmTypeFlightNodeBase.nodeUT (private): null — not found (logged by the loader), the save keeps the stock one.</summary>
        internal static AccessTools.FieldRef<AlarmTypeFlightNodeBase, double> NodeUT;

        static bool _failed;
    }

    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class Loader : MonoBehaviour
    {
        const string HarmonyId = "geny.alarmwarpguard";

        void Start()
        {
            HomesteadPace.Look();   // its own try: the line about the pace comes whatever happens to the patches below
            try
            {
                var lowering = AccessTools.Method(typeof(AlarmClockScenario), "HandleWarpActions");
                if (lowering == null)
                    Log.Warning("AlarmClockScenario.HandleWarpActions not found: with Homestead's pace the stock alarm clock may still bring " +
                                "the warp down earlier, a step at a time");
                else
                    new Harmony(HarmonyId + ".pace").Patch(lowering, prefix: new HarmonyMethod(typeof(StockLowering), nameof(StockLowering.Prefix)));
            }
            catch (Exception e)
            {
                Log.Error("the patch of the stock lowering not installed — with Homestead's pace the stock alarm clock may still bring the " +
                          "warp down earlier: " + e);
            }
            try
            {
                var target = AccessTools.Method(typeof(AlarmTypeFlightNodeBase), "OnScenarioUpdate");
                if (target == null)
                {
                    Log.Warning("AlarmTypeFlightNodeBase.OnScenarioUpdate not found: an alarm overshot in warp moves on as in the stock game");
                    return;
                }
                try
                {
                    HoldPassed.NodeUT = AccessTools.FieldRefAccess<AlarmTypeFlightNodeBase, double>("nodeUT");
                }
                catch (Exception e)
                {
                    Log.Warning("AlarmTypeFlightNodeBase.nodeUT not found — a kept time is not saved with the alarm: " + e.Message);
                }
                new Harmony(HarmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(HoldPassed), nameof(HoldPassed.Prefix)),
                    postfix: new HarmonyMethod(typeof(HoldPassed), nameof(HoldPassed.Postfix)));
                Log.Info("installed: warp lowered before alarms that stop it; an overshot orbit alarm fires at once");
            }
            catch (Exception e)
            {
                Log.Error("the patch of the orbit alarms not installed — an alarm overshot in warp moves on as in the stock game: " + e);
            }
        }
    }
}

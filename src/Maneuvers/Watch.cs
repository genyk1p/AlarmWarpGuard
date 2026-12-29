using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using AlarmWarpGuard.Maneuvers.Core;
using HarmonyLib;
using UnityEngine;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>
    /// The maneuvers of all ships (todo/missed-maneuver-tz.md, the player's word 2026-12-27): the time stops some minutes before a burn starts and when a maneuver has passed without being
    /// flown, and a window offers to go to the ship. <see cref="Guard"/> brings the warp down ahead of <see cref="NextStop"/> as it does ahead of an alarm.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class ManeuverWatch : MonoBehaviour
    {
        /// <summary>The flight plans are read anew this often and after every event about them, real seconds.</summary>
        const float GatherSeconds = 1;
        /// <summary>A scene is left alone at its start: ships and their maneuvers come one after another, real seconds.</summary>
        const float SettleSeconds = 2;
        /// <summary>An alarm not earlier than this before the burn speaks of the burn, seconds: the longest «how many minutes before» of the settings.</summary>
        const double AlarmReach = 30 * 60;

        /// <summary>The next moment at which the time must stop for a maneuver; infinite — none.</summary>
        internal static double NextStop { get; private set; } = double.PositiveInfinity;
        internal static string NextName { get; private set; } = "";
        /// <summary>The moment <see cref="Guard"/> has just brought the warp down to ×1 for: it comes some seconds later, and the player who flies the ship is spoken to as if the warp
        /// still ran. A player who stops the warp themselves is left alone. NaN — none.</summary>
        internal static double BroughtTo = double.NaN;
        /// <summary>The moment is over, seconds of the game.</summary>
        const double BroughtFor = 5;

        /// <summary>The pause is ours, not the player's.</summary>
        static bool paused;
        /// <summary>The player has just come to a ship from our window: of the maneuvers other ships had missed before, nothing is said until the time warp is switched on, or
        /// a second window would lead away before the first ship is seen to.</summary>
        static bool came;
        /// <summary>The time at which the player came; NaN — not from our window.</summary>
        double cameAt = double.NaN;
        /// <summary>Maneuvers of the ship the player flies whose last minutes came while the time went at its own pace.</summary>
        readonly HashSet<Planned> seen = new HashSet<Planned>();
        /// <summary>Closed with Esc: not asked again in this scene.</summary>
        readonly HashSet<Planned> hushed = new HashSet<Planned>();
        bool changed = true, failed;
        float gathered = -100;

        static MethodInfo hold;
        static bool holdLooked;

        void Start()
        {
            Plans.NewScene();
            Pilot.NewScene();
            NextStop = double.PositiveInfinity;
            BroughtTo = double.NaN;
            GameEvents.onManeuverAdded.Add(OnPlan);
            GameEvents.onManeuverRemoved.Add(OnPlan);
            GameEvents.onManeuversLoaded.Add(OnPlan);
            GameEvents.onVesselChange.Add(OnOwnShip);
            GameEvents.onVesselCreate.Add(OnShip);
            GameEvents.onVesselDestroy.Add(OnShip);
            GameEvents.onAlarmAdded.Add(OnAlarm);
            GameEvents.onAlarmRemoved.Add(OnAlarmGone);
            GameEvents.onAlarmTriggered.Add(OnAlarmFired);
        }

        void OnDestroy()
        {
            GameEvents.onManeuverAdded.Remove(OnPlan);
            GameEvents.onManeuverRemoved.Remove(OnPlan);
            GameEvents.onManeuversLoaded.Remove(OnPlan);
            GameEvents.onVesselChange.Remove(OnOwnShip);
            GameEvents.onVesselCreate.Remove(OnShip);
            GameEvents.onVesselDestroy.Remove(OnShip);
            GameEvents.onAlarmAdded.Remove(OnAlarm);
            GameEvents.onAlarmRemoved.Remove(OnAlarmGone);
            GameEvents.onAlarmTriggered.Remove(OnAlarmFired);
            NextStop = double.PositiveInfinity;
            Talk.Close();
            Unpause();
        }

        void OnPlan(Vessel v, PatchedConicSolver s)
        {
            Plans.Complete(s);
            changed = true;
        }

        void OnShip(Vessel v) => changed = true;

        void OnOwnShip(Vessel v)
        {
            changed = true;
            seen.Clear();
        }

        void OnAlarm(AlarmTypeBase a) => changed = true;
        void OnAlarmGone(uint id) => changed = true;

        /// <summary>The alarm of a maneuver has stopped the time: that is the word before the burn, a second one is not needed. An alarm set much earlier than the burn is a reminder
        /// of something else.</summary>
        void OnAlarmFired(AlarmTypeBase a)
        {
            changed = true;
            if (!(a is AlarmTypeManeuver alarm) || !(a.HaltWarp || a.PauseGame)) return;
            foreach (Planned m in Plans.Standing)
                if (Plans.Of(alarm, m) && alarm.ut >= m.Start - AlarmReach) m.Told = true;
        }

        void Update()
        {
            try
            {
                Look();
                failed = false;
            }
            catch (Exception e)
            {
                NextStop = double.PositiveInfinity;
                if (!Talk.Open) Unpause();
                // said once until a frame works again; the alarms are guarded as before
                if (!failed) Log.Error("the maneuvers are not watched: " + e);
                failed = true;
            }
        }

        void Look()
        {
            double next = double.PositiveInfinity;
            string name = "";
            Planned due = null;
            Say say = Say.Nothing;
            Wish wish = ManeuverWatchOptions.Wish;
            if (Settled() && wish.Watch)
            {
                double now = Planetarium.GetUniversalTime();
                if (changed || Time.realtimeSinceStartup - gathered > GatherSeconds)
                {
                    changed = false;
                    gathered = Time.realtimeSinceStartup;
                    Plans.Gather(now);
                }
                Vessel own = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
                bool warping = TimeWarp.CurrentRateIndex > 0 || Planetarium.TimeScale > 1.001;
                if (own != null) Pilot.Note(own, now, warping);
                if (came)
                {
                    came = false;
                    if (own != null) cameAt = now;
                }
                if (warping) cameAt = double.NaN;
                // by the rate the player has set: the clock itself may still be slowing down
                if (TimeWarp.CurrentRateIndex > 0 || now > BroughtTo + BroughtFor) BroughtTo = double.NaN;
                // already before the moment: at ×1 the start of the burn is counted anew, and the moment may come a second earlier
                bool brought = !double.IsNaN(BroughtTo);
                bool? flying = null;
                bool autopilot = false, waits = false;
                foreach (Planned m in Plans.Standing)
                {
                    if (Taken.Is(m)) continue;
                    Wish w = wish;
                    if (own != null && m.Ship == own.persistentId)
                    {
                        // the player is there: only the warp can carry them past it, and who saw the last minutes come at ×1 knows of them
                        if (!warping && !brought)
                        {
                            // the start of the burn may turn out to be later: an engine is switched on, the maneuver is changed
                            if (Rules.Now(m, now, wish) == Say.Soon) seen.Add(m);
                            else seen.Remove(m);
                            continue;
                        }
                        if (flying == null)
                        {
                            flying = Pilot.Flying(own);
                            autopilot = Pilot.Autopilot(own);
                            waits = autopilot && Pilot.AutopilotWaits();
                        }
                        // all is left to the autopilot, but for its lateness with the first maneuver: that is the one it flies
                        if (flying.Value || HeadsFor(m) || autopilot && !(waits && m == Pilot.First(own))) continue;
                        if (seen.Contains(m)) w.StopBefore = false;
                    }
                    bool his = autopilot && own != null && m.Ship == own.persistentId;
                    double stop = his ? Rules.NextFlown(m, now, w) : Rules.Next(m, now, w);
                    if (stop < next)
                    {
                        next = stop;
                        name = "maneuver of ship " + m.Ship.ToString(CultureInfo.InvariantCulture);
                    }
                    Say s = his ? Rules.NowFlown(m, now, w) : Rules.Now(m, now, w);
                    if (s == Say.Nothing || s == Say.Missed && (hushed.Contains(m) || m.UT <= cameAt) || due != null && due.UT <= m.UT) continue;
                    due = m;
                    say = s;
                }
                if (due != null && !Talk.Open && !(FlightDriver.Pause && !paused)) Tell(due, say, now, own != null && due.Ship == own.persistentId);
            }
            NextStop = next;
            NextName = name;
            if (paused && !Talk.Open) Unpause();
        }

        /// <summary>The scene has its ships, and the game its clock.</summary>
        static bool Settled()
        {
            if (!HighLogic.LoadedSceneIsGame || HighLogic.LoadedSceneIsEditor || FlightGlobals.fetch == null || Planetarium.fetch == null || TimeWarp.fetch == null) return false;
            if (Time.timeSinceLevelLoad < SettleSeconds && !paused) return false;
            return !HighLogic.LoadedSceneIsFlight || FlightGlobals.ready && FlightGlobals.ActiveVessel != null;
        }

        /// <summary>The stock «warp to» stops before this very maneuver by itself: the player has asked for it.</summary>
        static bool HeadsFor(Planned m) => Guard.AutoWarpEngaged(TimeWarp.fetch) && TimeWarp.fetch.warpToUT <= m.Start;

        void Tell(Planned m, Say say, double now, bool own)
        {
            // on our own pause there is nothing to stop, and a rate set then would start the clock
            if (!FlightDriver.Pause)
            {
                TimeWarp.fetch.CancelAutoWarp();
                TimeWarp.SetRate(0, true);
            }
            Log.Info($"{(say == Say.Soon ? "a burn ahead" : say == Say.Late ? "MechJeb is late with a burn" : "a maneuver missed")}: ship {m.Ship}, maneuver at {m.UT.ToString("0.0", CultureInfo.InvariantCulture)}, burn at " +
                     $"{m.Burn.ToString("0.0", CultureInfo.InvariantCulture)}, now {now.ToString("0.0", CultureInfo.InvariantCulture)}{(own ? ", the ship is flown" : "")}");
            if (say == Say.Soon) m.Told = true;
            if (say == Say.Late) m.Begun = true;
            if (own && say == Say.Soon)
            {
                Talk.Line(m, now);
                return;
            }
            HoldAutopilots();
            if (!FlightDriver.Pause)
            {
                paused = true;
                FlightDriver.SetPause(true, false);
            }
            try
            {
                Talk.Show(m, say, now, own ? null : (Action)(() => GoTo(m)), () => m.Left = true, () => Plans.Delete(m), () =>
                {
                    if (say == Say.Missed) hushed.Add(m);
                });
            }
            catch
            {
                // no window - no pause either, and not again in this scene
                hushed.Add(m);
                throw;
            }
        }

        static void Unpause()
        {
            if (!paused) return;
            paused = false;
            if (FlightDriver.Pause) FlightDriver.SetPause(false, false);
        }

        /// <summary>As the window of the stock alarm clock does it (AlarmClockMessageDialog.OnJump).</summary>
        static void GoTo(Planned m)
        {
            Unpause();
            Vessel v = Plans.ShipOf(m);
            if (v == null) return;
            came = true;
            if (HighLogic.LoadedSceneIsFlight)
            {
                FlightGlobals.SetActiveVessel(v);
                return;
            }
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            FlightDriver.StartAndFocusVessel("persistent", FlightGlobals.Vessels.IndexOf(v));
        }

        /// <summary>MechJeb asks for its warp anew every moment; the author's MechJebTweaks, found by name, keeps it from raising the warp until the player does.</summary>
        static void HoldAutopilots()
        {
            try
            {
                if (!holdLooked)
                {
                    holdLooked = true;
                    Type t = AccessTools.TypeByName("MechJebTweaks.WarpGuard.WarpHold");
                    hold = t == null ? null : AccessTools.Method(t, "Stopped", new[] { typeof(string) });
                    if (t != null && hold == null) Log.Warning("MechJebTweaks has no WarpHold.Stopped(string): MechJeb may speed time up again after a stop");
                }
                hold?.Invoke(null, new object[] { "Alarm Warp Guard" });
            }
            catch (Exception e)
            {
                Log.Error("MechJeb may speed time up again after a stop: " + e);
            }
        }
    }

    /// <summary>Lives through all scenes: carries the memory of the maneuvers into the save and back. A node of the game's own, not a ScenarioModule: without the mod the game drops it
    /// without a word.</summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class Keeper : MonoBehaviour
    {
        void Start()
        {
            DontDestroyOnLoad(gameObject);
            GameEvents.onGameStateSave.Add(OnSave);
            GameEvents.onGameStateLoad.Add(OnScene);
            GameEvents.onGameStatePostLoad.Add(OnLoad);
            GameEvents.onLevelWasLoadedGUIReady.Add(OnReady);
        }

        void OnSave(ConfigNode n)
        {
            try
            {
                // a game started from the main menu is written anew before it is loaded: what it had is handed on
                if (HighLogic.LoadedScene == GameScenes.MAINMENU) Plans.HandOn(HighLogic.CurrentGame?.config, n);
                else Plans.Save(n);
            }
            catch (Exception e)
            {
                Log.Error("what was said of the maneuvers is not saved: " + e);
            }
        }

        /// <summary>A game is put into a scene. Gone to a far ship from a flight, the game does not read its save again: it hands over the file it was once read from, and what was
        /// written since lies beside it (Game.Updated).</summary>
        void OnScene(ConfigNode n)
        {
            Game g = HighLogic.CurrentGame;
            OnLoad(g != null && g.config == n && g.additionalSystems != null ? g.additionalSystems : n);
        }

        /// <summary>A save has been read: before it comes to a scene the game may write it anew (a quicksave made in the space center).</summary>
        void OnLoad(ConfigNode n)
        {
            try
            {
                Plans.Load(n);
            }
            catch (Exception e)
            {
                Log.Error("what was said of the maneuvers is not read from the save: " + e);
            }
        }

        /// <summary>A new game has no save to read: nothing of the last one may stay.</summary>
        void OnReady(GameScenes s)
        {
            if (s == GameScenes.MAINMENU) Plans.Forget();
        }
    }
}

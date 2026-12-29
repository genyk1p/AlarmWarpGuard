using System;
using System.Collections.Generic;
using System.Globalization;
using AlarmWarpGuard.Maneuvers.Core;
using HarmonyLib;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>The maneuvers of all ships: where the game keeps them, and what the mod remembers of each. One list for the whole game; the save has a node of its own
    /// (<see cref="Keeper"/>).</summary>
    internal static class Plans
    {
        const string Node = "ALARM_WARP_GUARD", Item = "MANEUVER";

        /// <summary>All that is known, also of ships the scene has not loaded yet.</summary>
        static readonly List<Planned> known = new List<Planned>();
        /// <summary>Those that stand in the flight plans now.</summary>
        public static readonly List<Planned> Standing = new List<Planned>();
        /// <summary>The solvers whose list of maneuvers is complete: after a ship is loaded the game puts them in one a frame (PatchedConicSolver.Start), and until then an empty
        /// list does not mean that they were deleted.</summary>
        static readonly HashSet<PatchedConicSolver> complete = new HashSet<PatchedConicSolver>();
        static readonly List<AlarmTypeManeuver> alarms = new List<AlarmTypeManeuver>();

        static AccessTools.FieldRef<AlarmTypeManeuver, double> burnOfAlarm;
        static bool burnLooked;

        public static void Complete(PatchedConicSolver s)
        {
            if (s != null) complete.Add(s);
        }

        public static void NewScene()
        {
            complete.Clear();
            Standing.Clear();
        }

        public static void Forget()
        {
            known.Clear();
            NewScene();
        }

        // ---- reading the flight plans

        /// <summary>Reads the flight plans of all ships anew. What is remembered of maneuvers that stand in none is dropped.</summary>
        public static void Gather(double now)
        {
            Standing.Clear();
            ReadAlarms(now);
            List<Vessel> ships = FlightGlobals.Vessels;
            for (int i = 0; i < ships.Count; i++)
            {
                Vessel v = ships[i];
                if (v == null || v.vesselType == VesselType.Debris) continue;
                PatchedConicSolver s = v.patchedConicSolver;
                ConfigNode saved = v.flightPlanNode;
                bool any = saved != null && saved.CountNodes > 0;
                if (s != null && !any) complete.Add(s);
                if (s != null && complete.Contains(s))
                {
                    for (int j = 0; j < s.maneuverNodes.Count; j++) Stand(v, s.maneuverNodes[j].UT, s.maneuverNodes[j].DeltaV.magnitude);
                }
                else if (any)
                {
                    foreach (ConfigNode n in saved.GetNodes(Item))
                        if (TimeOf(n, out double ut)) Stand(v, ut, n.HasValue("dV") ? KSPUtil.ParseVector3d(n.GetValue("dV")).magnitude : 0);
                }
            }
            known.Clear();
            known.AddRange(Standing);
        }

        static void Stand(Vessel v, double ut, double deltaV)
        {
            Planned m = null;
            foreach (Planned k in known)
                if (k.Is(v.persistentId, ut))
                {
                    m = k;
                    break;
                }
            if (m == null) m = new Planned { Ship = v.persistentId, UT = ut };
            // the same moment, another maneuver: what was flown was the old one, and the start of the burn is the old one's until the ship tells the new
            if (m.DeltaV > 0 && Math.Abs(m.DeltaV - deltaV) > 0.01)
            {
                m.Done = false;
                m.Hearsay = true;
            }
            m.DeltaV = deltaV;
            m.Alarm = false;
            foreach (AlarmTypeManeuver a in alarms)
            {
                if (!Of(a, m)) continue;
                m.Alarm = true;
                if (!double.IsNaN(m.Burn)) continue;
                m.Burn = BurnOf(a, ut);
                m.Hearsay = true;
            }
            Standing.Add(m);
        }

        static bool TimeOf(ConfigNode n, out double ut) => double.TryParse(n.GetValue("UT"), NumberStyles.Float, CultureInfo.InvariantCulture, out ut);

        // ---- the game's own alarms on maneuvers

        /// <summary>The alarms on maneuvers that will stop the time and have not gone off.</summary>
        static void ReadAlarms(double now)
        {
            alarms.Clear();
            if (AlarmClockScenario.Instance == null || AlarmClockScenario.Instance.alarms == null) return;
            foreach (AlarmTypeBase a in AlarmClockScenario.Instance.alarms.Values)
                if (a is AlarmTypeManeuver m && !m.Triggered && m.ut > now && (m.HaltWarp || m.PauseGame)) alarms.Add(m);
        }

        public static bool Of(AlarmTypeManeuver a, Planned m) => m.Is(a.vesselId, a.ut + a.eventOffset);

        static double BurnOf(AlarmTypeManeuver a, double ut)
        {
            if (!burnLooked)
            {
                burnLooked = true;
                try
                {
                    burnOfAlarm = AccessTools.FieldRefAccess<AlarmTypeManeuver, double>("maneuverStartBurnUT");
                }
                catch (Exception e)
                {
                    Log.Warning("AlarmTypeManeuver.maneuverStartBurnUT not found - the start of a burn is known only of ships flown with the maneuver: " + e.Message);
                }
            }
            double t = burnOfAlarm != null ? burnOfAlarm(a) : 0;
            return t > 0 && t <= ut ? t : double.NaN;
        }

        /// <summary>The ship itself. Not by FlightGlobals.FindVessel: opening the list of saves empties the game's table of ships until the next scene.</summary>
        public static Vessel ShipOf(Planned m)
        {
            foreach (Vessel v in FlightGlobals.Vessels)
                if (v != null && v.persistentId == m.Ship) return v;
            Log.Warning($"ship {m.Ship} of the maneuver is not found");
            return null;
        }

        // ---- deleting

        /// <summary>Takes this maneuver out of the ship's flight plan, with the alarm on it; the others stay.</summary>
        public static void Delete(Planned m)
        {
            Vessel v = ShipOf(m);
            if (v != null)
            {
                PatchedConicSolver s = v.patchedConicSolver;
                ManeuverNode flown = s != null ? s.maneuverNodes.Find(n => m.Is(m.Ship, n.UT)) : null;
                if (flown != null) flown.RemoveSelf();
                Remove(v.flightPlanNode, m);
                if (v.protoVessel != null) Remove(v.protoVessel.flightPlan, m);
            }
            var clock = AlarmClockScenario.Instance;
            if (clock != null && clock.alarms != null)
                foreach (AlarmTypeBase a in new List<AlarmTypeBase>(clock.alarms.Values))
                    if (a is AlarmTypeManeuver t && Of(t, m)) AlarmClockScenario.DeleteAlarm(a.Id);
            Standing.Remove(m);
            known.Remove(m);
        }

        static void Remove(ConfigNode plan, Planned m)
        {
            if (plan == null) return;
            foreach (ConfigNode n in plan.GetNodes(Item))
                if (TimeOf(n, out double ut) && m.Is(m.Ship, ut)) plan.RemoveNode(n);
        }

        // ---- the save

        public static void Save(ConfigNode game)
        {
            game.RemoveNodes(Node);
            ConfigNode all = null;
            var c = CultureInfo.InvariantCulture;
            foreach (Planned m in known)
            {
                if (double.IsNaN(m.Burn) && !m.Told && !m.Left && !m.Done) continue;
                ConfigNode n = (all ?? (all = game.AddNode(Node))).AddNode(Item);
                n.AddValue("ship", m.Ship.ToString(c));
                n.AddValue("UT", m.UT.ToString("R", c));
                if (!double.IsNaN(m.Burn)) n.AddValue("burn", m.Burn.ToString("R", c));
                if (!double.IsNaN(m.Burn) && m.Hearsay) n.AddValue("hearsay", "True");
                if (m.Told) n.AddValue("told", "True");
                if (m.Left) n.AddValue("left", "True");
                if (m.Done) n.AddValue("done", "True");
            }
        }

        static ConfigNode Of(ConfigNode save) => (save?.GetNode("GAME") ?? save)?.GetNode(Node);

        public static void HandOn(ConfigNode from, ConfigNode game)
        {
            ConfigNode all = Of(from);
            if (all != null) game.SetNode(Node, all, true);
        }

        public static void Load(ConfigNode save)
        {
            Forget();
            ConfigNode all = Of(save);
            if (all == null) return;
            foreach (ConfigNode n in all.GetNodes(Item))
            {
                if (!uint.TryParse(n.GetValue("ship"), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint ship) || !TimeOf(n, out double ut)) continue;
                var m = new Planned { Ship = ship, UT = ut, Told = n.HasValue("told"), Left = n.HasValue("left"), Done = n.HasValue("done"), Hearsay = n.HasValue("hearsay") };
                if (double.TryParse(n.GetValue("burn"), NumberStyles.Float, CultureInfo.InvariantCulture, out double burn)) m.Burn = burn;
                known.Add(m);
            }
        }
    }
}

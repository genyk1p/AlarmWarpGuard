using System;
using System.Collections.Generic;
using System.Reflection;
using AlarmWarpGuard.Maneuvers.Core;
using HarmonyLib;
using UnityEngine;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>The ship the player flies: whether its maneuver is being flown right now, when its burn starts, whether it is flown already.</summary>
    internal static class Pilot
    {
        static readonly List<ModuleEngines> engines = new List<ModuleEngines>();
        static readonly List<PartModule> mechJebs = new List<PartModule>();
        static Vessel ship;
        static int parts;
        static double lastCount;
        /// <summary>The burn is not over yet, real seconds: one stage has run dry and the next is not lit, or a ship that thrusts in the time warp has just gone into it (the game
        /// shuts the throttle for a moment there, ModuleEnginesWarp of KSP Interstellar Extended opens it again).</summary>
        const float Between = 5;
        static float burnt = -Between;

        static Type core;
        static FieldInfo executor, state, onRcs;
        static PropertyInfo enabled;
        static object burns;
        /// <summary>Less than this share of a maneuver left: it has been burnt in part.</summary>
        const double Whole = 0.99;
        static bool looked;

        public static void NewScene()
        {
            ship = null;
            burnt = -Between;
            engines.Clear();
            mechJebs.Clear();
        }

        /// <summary>The burn runs: nothing is to be stopped for this ship.</summary>
        public static bool Flying(Vessel v)
        {
            Look(v);
            return Burning(v) || Time.realtimeSinceStartup - burnt < Between;
        }

        /// <summary>MechJeb carries the maneuver out.</summary>
        public static bool Autopilot(Vessel v)
        {
            Look(v);
            return Node() != null;
        }

        /// <summary>MechJeb carries a maneuver out and waits for its burn, which the main engine is to do: it can be late. By the thrusters («RCS Burn») the engine stays silent, and the start
        /// the game counts is not about them; the game counts to half of the burn as MechJeb does, unless the player has chosen another share at the navball.</summary>
        public static bool AutopilotWaits()
        {
            object node = Node();
            return node != null && burns != null && !burns.Equals(state.GetValue(node)) && !(bool)onRcs.GetValue(node) && GameSettings.DELTAV_BURN_PERCENTAGE <= 0.5f;
        }

        /// <summary>The executor of maneuvers that is at work; null — none.</summary>
        static object Node()
        {
            foreach (PartModule m in mechJebs)
                if (m != null && executor.GetValue(m) is object node && (bool)enabled.GetValue(node, null)) return node;
            return null;
        }

        /// <summary>What is remembered of the maneuver the ship flies next; null — it has none.</summary>
        public static Planned First(Vessel v)
        {
            PatchedConicSolver s = v.patchedConicSolver;
            return s == null || s.maneuverNodes.Count == 0 ? null : Plans.Standing.Find(p => p.Is(v.persistentId, s.maneuverNodes[0].UT));
        }

        static bool Burning(Vessel v)
        {
            foreach (ModuleEngines e in engines)
                if (e != null && e.EngineIgnited && !e.flameout && (v.ctrlState.mainThrottle > 0 || e.throttleLocked || e.independentThrottle && e.independentThrottlePercentage > 0))
                {
                    burnt = Time.realtimeSinceStartup;
                    return true;
                }
            return false;
        }

        /// <summary>What only the flown ship tells of its first maneuver: the start of the burn, and that it is flown.</summary>
        public static void Note(Vessel v, double now, bool warping)
        {
            PatchedConicSolver s = v.patchedConicSolver;
            if (s == null || s.maneuverNodes.Count == 0) return;
            Look(v);
            bool burning = Burning(v);
            ManeuverNode n = s.maneuverNodes[0];
            Planned m = First(v);
            if (m == null || m.Done) return;

            // the residue has a sense only around the body of the maneuver; the save keeps the whole delta-v, so it must be noted now
            if (n.patch != null && n.nextPatch != null && v.orbit.referenceBody == n.patch.referenceBody)
            {
                double whole = n.DeltaV.magnitude, left = n.GetBurnVector(n.patch).magnitude;
                if (left < Whole * whole) m.Begun = true;
                if (Rules.Flown(whole, left))
                {
                    m.Done = true;
                    return;
                }
            }

            // «in so many seconds» is counted anew each frame by the ball of the burn; at a high rate the frame is too long for it, during the burn it shrinks,
            // and the same number twice is one that nobody counts any more
            double count = n.startBurnIn;
            if (warping || burning || count == lastCount) return;
            lastCount = count;
            // of the orbit the maneuver stands on, as the navball does it: it may be the one after a flyby
            Rules.Known(m, BurnCount.Start(v, m, n.GetBurnVector(n.patch).magnitude, now, count), now);
        }

        static void Look(Vessel v)
        {
            if (v == ship && v.parts.Count == parts) return;
            ship = v;
            parts = v.parts.Count;
            engines.Clear();
            mechJebs.Clear();
            FindMechJeb();
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                {
                    if (m is ModuleEngines e) engines.Add(e);
                    else if (enabled != null && core.IsInstanceOfType(m)) mechJebs.Add(m);
                }
        }

        static void FindMechJeb()
        {
            if (looked) return;
            looked = true;
            core = AccessTools.TypeByName("MuMech.MechJebCore");
            if (core == null) return;
            executor = AccessTools.Field(core, "Node");
            enabled = executor != null ? AccessTools.Property(executor.FieldType, "Enabled") : null;
            if (executor != null)
            {
                state = AccessTools.Field(executor.FieldType, "State");
                onRcs = AccessTools.Field(executor.FieldType, "RCSOnly");
                if (state != null && state.FieldType.IsEnum && Enum.IsDefined(state.FieldType, "BURN") && onRcs != null && onRcs.FieldType == typeof(bool)) burns = Enum.Parse(state.FieldType, "BURN");
                else Log.Warning("MechJeb is installed, but the state of its executor of maneuvers is not read: nothing is said when it is late with a burn");
            }
            if (enabled == null) Log.Warning("MechJeb is installed, but its executor of maneuvers is not found (MechJebCore.Node.Enabled): the time may be stopped while it flies one");
        }
    }
}

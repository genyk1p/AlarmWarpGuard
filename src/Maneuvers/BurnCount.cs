using System;
using System.Collections.Generic;
using AlarmWarpGuard.Maneuvers.Core;
using UnityEngine;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>
    /// The start of the burn of the ship the player flies. The game counts it at the navball (ManeuverNode.startBurnIn), and that number is wrong when the game's delta-v does not reach the
    /// maneuver: with propellant for more than 100 000 s it gives the stage up and starts every burn a day early (the player's word 2026-12-28: «MechJeb is late» two days before the
    /// maneuver); engines it has not counted at all start at the maneuver itself. Then the burn is counted here, by the lit engines.
    /// </summary>
    internal static class BurnCount
    {
        /// <summary>An engine that drinks less gives nothing, t/s: engines of KSP Interstellar Extended without power keep a flow of 1e-10. An ion engine at 1 % drinks 5e-7.</summary>
        const double Nothing = 1e-9;
        /// <summary>The engines and their propellant are looked over this often, real seconds.</summary>
        const float LookSeconds = 0.5f;

        static readonly List<CountedStage> stages = new List<CountedStage>();
        static Vessel ship;
        static float lookedAt = -100;
        static Burn.Lit lit;
        static Planned told, untold;
        static bool counted;
        static Vessel countedShip;

        /// <summary>NaN — not known: no engine is lit, or its propellant is not enough.</summary>
        /// <param name="left">What is left of the maneuver, m/s.</param>
        public static double Start(Vessel v, Planned m, double left, double now, double startBurnIn)
        {
            VesselDeltaV game = v.VesselDeltaV;
            // a ship just come to: until its stages are counted the navball makes the number of the last ship's
            if (game != null && GameSettings.DELTAV_CALCULATIONS_ENABLED && game.DoStockSimulation && !game.IsReady) return double.NaN;
            double share = Mathf.Clamp01(GameSettings.DELTAV_BURN_PERCENTAGE);
            bool was = counted && countedShip == v;
            countedShip = v;
            counted = Counted(v, game, left * share);
            // the stages are counted before this frame, the number of the navball comes after it: the first one may still be of the old stages
            if (counted) return was ? Rules.BurnStart(now, startBurnIn, m.UT) : double.NaN;
            Look(v);
            double start = Burn.Start(m.UT, left, share, v.totalMass, lit);
            if (!double.IsNaN(start) && told != m)
            {
                told = m;
                Log.Info($"the game's delta-v does not reach the maneuver of ship {m.Ship} ({left:F1} m/s), and its start of the burn, in {startBurnIn:F0} s, is not used; by the lit engines, " +
                         $"{lit.Thrust:F2} kN on {v.totalMass:F2} t, it starts in {start - now:F0} s, {m.UT - start:F0} s before the maneuver");
            }
            else if (double.IsNaN(start) && untold != m)
            {
                untold = m;
                Log.Info($"the start of the burn of ship {m.Ship} ({left:F1} m/s) is not counted: the game's delta-v does not reach it, and no engine is lit or the lit ones have too little propellant; " +
                         (double.IsNaN(m.Burn) ? "the time will be stopped for the maneuver itself" : "the start known before stays"));
            }
            return start;
        }

        static bool Counted(Vessel v, VesselDeltaV d, double before)
        {
            if (d == null || d.OperatingStageInfo == null) return false;
            stages.Clear();
            foreach (DeltaVStageInfo s in d.OperatingStageInfo)
            {
                // the delta-v the game takes for the navball (NavBallBurnVector.CalculateBurnTime)
                double deltaV = v.ctrlState.mainThrottle > 0 && KSP.UI.Screens.StageManager.CurrentStage <= s.stage ? s.deltaVActual : v.atmDensity > 0 ? s.deltaVatASL : s.deltaVinVac;
                int records = s.deltaVCalcs == null ? 0 : s.deltaVCalcs.Count;
                stages.Add(new CountedStage { DeltaV = deltaV, Seconds = s.stageBurnTime, Written = records == 0 ? double.NaN : s.deltaVCalcs[records - 1].time });
            }
            return Burn.Counted(before, stages);
        }

        /// <summary>The lit engines at full throttle with their limiters: the thrust, what they drink, and how long the propellant lasts so.</summary>
        static void Look(Vessel v)
        {
            if (v == ship && Time.realtimeSinceStartup - lookedAt < LookSeconds) return;
            ship = v;
            lookedAt = Time.realtimeSinceStartup;
            lit = new Burn.Lit();
            var draws = new List<Burn.Draw>();
            foreach (Part part in v.parts)
                foreach (PartModule module in part.Modules)
                {
                    if (!(module is ModuleEngines e) || !e.EngineIgnited || !e.isEnabled || e.flameout || !e.isOperational) continue;
                    double share = e.thrustPercentage / 100 * (e.independentThrottle && !e.throttleLocked ? e.independentThrottlePercentage / 100 : 1);
                    double flow = (e.minFuelFlow + (e.maxFuelFlow - e.minFuelFlow) * share) * e.flowMultiplier;
                    double isp = e.atmosphereCurve.Evaluate((float)part.staticPressureAtm);
                    if (!(flow > Nothing) || !(isp > 0)) continue;
                    lit.Thrust += flow * isp * e.g;
                    lit.Flow += flow;
                    AddDraws(draws, part, e, flow);
                }
            lit.FuelSeconds = Burn.FuelSeconds(draws);
        }

        /// <summary>What the engine takes from the tanks. The charge weighs nothing and is not counted (it is made on the way), nor is the air of the intakes.</summary>
        static void AddDraws(List<Burn.Draw> draws, Part part, ModuleEngines e, double flow)
        {
            foreach (Propellant p in e.propellants)
            {
                if (p.resourceDef == null || !(p.resourceDef.density > 0) || p.name.StartsWith("Intake", StringComparison.Ordinal) || !(e.mixtureDensity > 0)) continue;
                var tanks = new Dictionary<int, double>();
                switch (p.GetFlowMode())
                {
                    case ResourceFlowMode.NO_FLOW:
                        AddTank(tanks, part, p.id);
                        break;
                    case ResourceFlowMode.STACK_PRIORITY_SEARCH:
                    case ResourceFlowMode.STAGE_STACK_FLOW:
                    case ResourceFlowMode.STAGE_STACK_FLOW_BALANCE:
                        foreach (Part tank in part.crossfeedPartSet.GetParts()) AddTank(tanks, tank, p.id);
                        break;
                    default:
                        foreach (Part tank in part.vessel.parts) AddTank(tanks, tank, p.id);
                        break;
                }
                draws.Add(new Burn.Draw { Resource = p.id, PerSecond = flow / e.mixtureDensity * p.ratio, Tanks = tanks });
            }
        }

        static void AddTank(Dictionary<int, double> tanks, Part part, int resource)
        {
            PartResource r = part.Resources.Get(resource);
            if (r != null && r.flowState && r.amount > 0) tanks[part.GetInstanceID()] = r.amount;
        }
    }
}

using AlarmWarpGuard.Maneuvers.Core;
using KSP.Localization;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>The game's difficulty settings, page «Alarm Warp Guard». The save keeps it by the name of the class alone: it must not be met in another mod.</summary>
    public class ManeuverWatchOptions : GameParameters.CustomParameterNode
    {
        const int Usual = 3;

        public override string Title => Localizer.Format("#AlarmWarpGuard_Set_Title");
        public override GameParameters.GameMode GameMode => GameParameters.GameMode.ANY;
        public override string Section => "AlarmWarpGuard";
        public override string DisplaySection => "Alarm Warp Guard";
        public override int SectionOrder => 1;
        public override bool HasPresets => false;

        [GameParameters.CustomParameterUI("#AlarmWarpGuard_Set_Watch", toolTip = "#AlarmWarpGuard_Set_Watch_Tip")]
        public bool watch = true;

        [GameParameters.CustomParameterUI("#AlarmWarpGuard_Set_Before", toolTip = "#AlarmWarpGuard_Set_Before_Tip")]
        public bool stopBefore = true;

        [GameParameters.CustomIntParameterUI("#AlarmWarpGuard_Set_Minutes", minValue = 1, maxValue = 30, stepSize = 1)]
        public int minutes = Usual;

        public static Wish Wish
        {
            get
            {
                var o = HighLogic.CurrentGame?.Parameters?.CustomParams<ManeuverWatchOptions>();
                return new Wish { Watch = o?.watch ?? true, StopBefore = o?.stopBefore ?? true, Lead = 60 * (o?.minutes ?? Usual) };
            }
        }
    }
}

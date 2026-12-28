using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AlarmWarpGuard.Maneuvers.Core;
using KSP.Localization;
using UnityEngine;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>What the player reads: the two windows and the line on the screen.</summary>
    internal static class Talk
    {
        const float Width = 380, ButtonWidth = 360, ButtonHeight = 30;

        static PopupDialog window;

        public static bool Open => window != null;

        /// <param name="go">Null for the ship the player flies already.</param>
        /// <param name="closed">Any way of closing it without an answer (Esc).</param>
        public static void Show(Planned m, Say say, double now, Action go, Action leave, Action delete, Action closed)
        {
            Vessel v = Plans.ShipOf(m);
            bool missed = say == Say.Missed;
            var text = new StringBuilder("<align=left>");
            text.Append(Localizer.Format("#AlarmWarpGuard_Ship", v != null ? v.GetDisplayName() : "?")).Append('\n');
            if (!missed && m.Burn < m.UT) text.Append(Localizer.Format("#AlarmWarpGuard_Burn", When(m.Burn, now))).Append('\n');
            text.Append(Localizer.Format("#AlarmWarpGuard_Maneuver", When(m.UT, now))).Append('\n');
            text.Append(Localizer.Format("#AlarmWarpGuard_DeltaV", Speed(m.DeltaV)));
            if (missed) text.Append("\n\n").Append(Localizer.Format("#AlarmWarpGuard_Advice"));
            if (say == Say.Late) text.Append("\n\n").Append(Localizer.Format("#AlarmWarpGuard_Late_Advice"));

            string why = go != null ? WhyNot() : null;
            if (why != null) text.Append("\n\n").Append(why);
            text.Append("</align>");

            var rows = new List<DialogGUIBase>();
            if (go != null) rows.Add(Button("#AlarmWarpGuard_Go", go, why == null));
            if (missed)
            {
                rows.Add(Button("#AlarmWarpGuard_Delete", delete, true));
                rows.Add(Button("#AlarmWarpGuard_Leave", leave, true));
                rows.Add(new DialogGUILabel("<align=center><size=11>" + Localizer.Format("#AlarmWarpGuard_Leave_Note") + "</size></align>", ButtonWidth));
            }
            else rows.Add(Button("#AlarmWarpGuard_On", closed, true));

            window = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new MultiOptionDialog("AlarmWarpGuardManeuver", text.ToString(), Localizer.Format(missed ? "#AlarmWarpGuard_Missed" : say == Say.Late ? "#AlarmWarpGuard_Late" : "#AlarmWarpGuard_Soon"),
                    HighLogic.UISkin, Width, new DialogGUIVerticalLayout(rows.ToArray())),
                false, HighLogic.UISkin);
            window.OnDismiss = () => closed();
        }

        /// <summary>The line on the screen for the ship the player flies.</summary>
        public static void Line(Planned m, double now)
        {
            bool burn = m.Burn < m.UT;
            string left = KSPUtil.PrintTime(Math.Max(0, m.Start - now), 2, false);
            ScreenMessages.PostScreenMessage(Localizer.Format(burn ? "#AlarmWarpGuard_Line_Burn" : "#AlarmWarpGuard_Line_Maneuver", left), 8, ScreenMessageStyle.UPPER_CENTER);
        }

        public static void Close()
        {
            if (window == null) return;
            window.OnDismiss = null;
            window.Dismiss();
            window = null;
        }

        static DialogGUIButton Button(string key, Action act, bool can) =>
            new DialogGUIButton(Localizer.Format(key), () =>
            {
                // the answer is given: the closing that follows is not «Esc»
                if (window != null) window.OnDismiss = null;
                window = null;
                act();
            }, () => can, ButtonWidth, ButtonHeight, true);

        /// <summary>Why the game would not leave this ship now, in its own words; null — it would.</summary>
        static string WhyNot()
        {
            if (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel == null) return null;
            ClearToSaveStatus s = FlightGlobals.ClearToSave(false);
            return s == ClearToSaveStatus.CLEAR ? null : FlightGlobals.GetNotClearToSaveStatusReason(s, Localizer.Format("#AlarmWarpGuard_Attempt"));
        }

        static string When(double ut, double now) => ut <= now && ut > now - 1 ? Localizer.Format("#AlarmWarpGuard_Now")
            : ut > now
            ? Localizer.Format("#AlarmWarpGuard_In", KSPUtil.PrintTime(Math.Max(1, ut - now), 3, false))
            : Localizer.Format("#AlarmWarpGuard_Ago", KSPUtil.PrintTime(now - ut, 3, false));

        static string Speed(double v)
        {
            string s = v.ToString(v < 100 ? "N1" : "N0", CultureInfo.InvariantCulture);
            return Localizer.CurrentLanguage == "ru" ? s.Replace(',', '\u00A0').Replace('.', ',') : s;
        }
    }
}

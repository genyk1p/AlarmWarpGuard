using System;
using AlarmWarpGuard.Maneuvers.Core;

namespace AlarmWarpGuard.Maneuvers
{
    /// <summary>
    /// Maneuvers another mod flies by itself, ship after ship: nothing is said about them, that mod goes to the ships and stops the time where it has to. Set by name by Relay
    /// Formation (Run/Hands.cs there) while it flies the formation: keep the class, the field and its type.
    /// </summary>
    public static class Taken
    {
        /// <summary>Is the maneuver of this ship (persistentId) at this time cared for; null — nobody flies any.</summary>
        public static Func<uint, double, bool> By;

        internal static bool Is(Planned m)
        {
            if (By == null) return false;
            try
            {
                return By(m.Ship, m.UT);
            }
            catch (Exception e)
            {
                By = null;
                Log.Error("the mod that flies the maneuvers does not answer, they are watched again: " + e);
                return false;
            }
        }
    }
}

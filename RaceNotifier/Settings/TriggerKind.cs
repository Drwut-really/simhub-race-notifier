using System;

namespace RaceNotifier.Settings
{
    /// <summary>
    /// What makes a message send itself. Numeric values are explicit and MUST stay stable — they
    /// persist to JSON in SimHub\PluginsData\Common (same reasoning as DestinationType).
    /// </summary>
    public enum TriggerKind
    {
        /// <summary>Only a bound wheel button sends it. The default, and the behavior before triggers existed.</summary>
        ButtonOnly = 0,
        Flag = 1,
        EnteringPit = 2,
        LeavingPit = 3,
        FastestLap = 4,

        /// <summary>
        /// The current lap number increased. Fires once per lap completed, on the same data tick
        /// that saw the change — unlike a SimHub-side event bound to SendMessage, which can run
        /// before this plugin's DataUpdate and render {laptime} from the PREVIOUS lap.
        /// </summary>
        LapCompleted = 5
    }

    /// <summary>
    /// Which flag a <see cref="TriggerKind.Flag"/> trigger watches. Values double as BIT POSITIONS
    /// in the flag mask the trigger engine compares, so they must stay contiguous from 0 and stable.
    /// </summary>
    public enum FlagKind
    {
        // Portable: resolved from the normalized StatusDataBase Flag_* ints in every SimHub game.
        Green = 0,
        Yellow = 1,
        Blue = 2,
        White = 3,
        Black = 4,
        Orange = 5,
        Checkered = 6,

        // iRacing only: resolved from iRacingSDK SessionFlags. Inert in every other sim, because
        // SimHub's normalized layer has no equivalent for any of them.
        Caution = 7,
        TenToGo = 8,
        FiveToGo = 9,
        OneLapToGreen = 10
    }

    /// <summary>
    /// Session bucket a trigger can be restricted to. Values double as bit positions in
    /// TriggerRule.SessionMask. "Other" is the catch-all: warmup, hotlap, testing, and any session
    /// name the game reports that we cannot classify.
    /// </summary>
    public enum SessionKind
    {
        Practice = 0,
        Qualifying = 1,
        Race = 2,
        Other = 3
    }

    public static class FlagKinds
    {
        /// <summary>
        /// True for flags that only ever resolve from iRacing raw data. The settings UI labels these
        /// so a user in another sim is not left wondering why the message never sends.
        /// </summary>
        public static bool IsIRacingOnly(FlagKind kind)
        {
            return kind >= FlagKind.Caution;
        }

        /// <summary>Driver-facing name for a flag. "Meatball" rather than "Orange" — that is what
        /// a crew actually calls it, and it is unambiguous in a team message.</summary>
        public static string DisplayName(FlagKind kind)
        {
            switch (kind)
            {
                case FlagKind.Green: return "Green";
                case FlagKind.Yellow: return "Yellow";
                case FlagKind.Blue: return "Blue";
                case FlagKind.White: return "White";
                case FlagKind.Black: return "Black";
                case FlagKind.Orange: return "Meatball";
                case FlagKind.Checkered: return "Checkered";
                case FlagKind.Caution: return "Caution";
                case FlagKind.TenToGo: return "10 to go";
                case FlagKind.FiveToGo: return "5 to go";
                case FlagKind.OneLapToGreen: return "One lap to green";
                default: return kind.ToString();
            }
        }

        /// <summary>
        /// Names every flag currently raised in a flag bitmask, joined with " + ", or null when
        /// none are. Used as the fallback for {flag} when the game leaves Flag_Name blank — which
        /// iRacing does for the meatball, even though it does set Flag_Orange.
        /// </summary>
        public static string Describe(int flagBits)
        {
            if (flagBits == 0) return null;

            string result = null;
            foreach (FlagKind kind in Enum.GetValues(typeof(FlagKind)))
            {
                if ((flagBits & (1 << (int)kind)) == 0) continue;
                result = result == null ? DisplayName(kind) : result + " + " + DisplayName(kind);
            }
            return result;
        }
    }
}

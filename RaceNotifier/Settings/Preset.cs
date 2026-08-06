using System.Collections.Generic;

namespace RaceNotifier.Settings
{
    /// <summary>
    /// One user-created message preset. <see cref="ActionIndex"/> is the stable identity:
    /// it maps to the SimHub action "RaceNotifierPlugin.SendMessage&lt;ActionIndex&gt;" and is the
    /// per-preset cooldown key. List order is purely cosmetic.
    /// </summary>
    public class Preset
    {
        /// <summary>
        /// Stable button-slot index (>= 1). Assigned once at creation and never changed after.
        /// 0 means "unassigned" — <see cref="RaceNotifierSettings.EnsureInitialized"/> will assign one.
        /// </summary>
        public int ActionIndex { get; set; } = 0;

        /// <summary>Optional friendly label; UI falls back to "Message &lt;ActionIndex&gt;" when blank.</summary>
        public string Name { get; set; } = "";

        public bool Enabled { get; set; } = false;
        public string Text { get; set; } = "";

        /// <summary>Ids of the Destinations this preset sends to.</summary>
        public List<string> TargetDestinationIds { get; set; } = new List<string>();

        /// <summary>Minimum seconds between sends for this preset (anti double-fire / rate limit).</summary>
        public double CooldownSeconds { get; set; } = 3.0;

        /// <summary>
        /// What makes this message send itself, in ADDITION to its bound button. Defaults to
        /// ButtonOnly so a settings file written before triggers existed keeps behaving identically.
        /// </summary>
        public TriggerKind Trigger { get; set; } = TriggerKind.ButtonOnly;

        /// <summary>Which flag to watch. Only meaningful when <see cref="Trigger"/> is Flag.</summary>
        public FlagKind TriggerFlag { get; set; } = FlagKind.Yellow;

        // Which session types an AUTOMATIC send is allowed in. Defaults to race only, so a new
        // trigger cannot surprise you in practice. They do not affect button presses at all.
        // All four false means "never send automatically" - a legitimate way to park a trigger.
        public bool FireInPractice { get; set; } = false;
        public bool FireInQualifying { get; set; } = false;
        public bool FireInRace { get; set; } = true;
        public bool FireInOther { get; set; } = false;
    }
}

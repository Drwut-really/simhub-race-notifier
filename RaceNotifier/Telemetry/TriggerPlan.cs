using System;
using System.Collections.Generic;
using RaceNotifier.Settings;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// One preset's automatic-send rule, flattened to value types. Holds NO reference back to the
    /// Preset it was built from — that is what makes it safe to read from SimHub's data thread while
    /// the settings UI edits the real objects on the WPF thread.
    /// </summary>
    public sealed class TriggerRule
    {
        public int ActionIndex { get; }
        public TriggerKind Kind { get; }
        public FlagKind Flag { get; }

        /// <summary>Bit (int)SessionKind set when that session type is ticked.</summary>
        public int SessionMask { get; }

        public TriggerRule(int actionIndex, TriggerKind kind, FlagKind flag, int sessionMask)
        {
            ActionIndex = actionIndex;
            Kind = kind;
            Flag = flag;
            SessionMask = sessionMask;
        }

        /// <summary>
        /// False for every session when the user unticked all four boxes. That is a legitimate way
        /// to park a trigger without deleting it, so it is allowed — the settings UI warns instead.
        /// </summary>
        public bool AllowsSession(SessionKind session)
        {
            return (SessionMask & (1 << (int)session)) != 0;
        }
    }

    /// <summary>
    /// Immutable set of automatic-send rules plus the global gates. Rebuilt whole on the WPF thread
    /// after any settings edit and swapped into a volatile field, so the data thread never
    /// enumerates a List someone else is mutating.
    /// </summary>
    public sealed class TriggerPlan
    {
        private static readonly TriggerRule[] NoRules = new TriggerRule[0];

        public static readonly TriggerPlan Empty = new TriggerPlan(false, false, false, NoRules);

        public bool AutoMessagesEnabled { get; }
        public bool AllowDuringReplay { get; }
        public bool AllowWhileSpectating { get; }

        /// <summary>Read-only view, so a caller cannot cast back and mutate the array.</summary>
        public IReadOnlyList<TriggerRule> Rules { get; }

        private TriggerPlan(bool autoMessagesEnabled, bool allowDuringReplay,
                            bool allowWhileSpectating, TriggerRule[] rules)
        {
            AutoMessagesEnabled = autoMessagesEnabled;
            AllowDuringReplay = allowDuringReplay;
            AllowWhileSpectating = allowWhileSpectating;
            Rules = Array.AsReadOnly(rules);
        }

        /// <summary>
        /// Deep-copies the current settings into a fresh immutable plan. Only presets that are
        /// enabled, have a real trigger, and own a bindable slot become rules — so for the common
        /// all-button-only config Rules is empty and the per-tick loop costs nothing.
        /// </summary>
        public static TriggerPlan Build(RaceNotifierSettings settings)
        {
            if (settings == null || settings.Presets == null)
                return Empty;

            var rules = new List<TriggerRule>();
            foreach (var preset in settings.Presets)
            {
                if (preset == null) continue;
                if (!preset.Enabled) continue;
                if (preset.Trigger == TriggerKind.ButtonOnly) continue;
                if (preset.ActionIndex < 1 || preset.ActionIndex > RaceNotifierSettings.MaxMessages) continue;

                // Settings are hand-editable JSON and C# does NOT range-check enums on
                // deserialization. FlagKind values are used as shift counts, and C# masks shift
                // counts - so a corrupt TriggerFlag of 32 would become (1 << 0) and silently fire
                // on Green. Reject unknown values here rather than acting on garbage.
                if (!Enum.IsDefined(typeof(TriggerKind), preset.Trigger)) continue;
                if (preset.Trigger == TriggerKind.Flag
                    && !Enum.IsDefined(typeof(FlagKind), preset.TriggerFlag)) continue;

                rules.Add(new TriggerRule(
                    preset.ActionIndex,
                    preset.Trigger,
                    preset.TriggerFlag,
                    SessionMaskOf(preset)));
            }

            return new TriggerPlan(
                settings.AutoMessagesEnabled,
                settings.AllowAutoDuringReplay,
                settings.AllowAutoWhileSpectating,
                rules.Count == 0 ? NoRules : rules.ToArray());
        }

        private static int SessionMaskOf(Preset preset)
        {
            int mask = 0;
            if (preset.FireInPractice) mask |= 1 << (int)SessionKind.Practice;
            if (preset.FireInQualifying) mask |= 1 << (int)SessionKind.Qualifying;
            if (preset.FireInRace) mask |= 1 << (int)SessionKind.Race;
            if (preset.FireInOther) mask |= 1 << (int)SessionKind.Other;
            return mask;
        }
    }
}

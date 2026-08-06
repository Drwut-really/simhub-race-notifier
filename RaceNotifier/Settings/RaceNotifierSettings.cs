using System.Collections.Generic;
using System.Linq;

namespace RaceNotifier.Settings
{
    /// <summary>
    /// Root settings object, persisted by SimHub via ReadCommonSettings/SaveCommonSettings
    /// (JSON in SimHub\PluginsData\Common). Secrets live here, never in the repo.
    /// </summary>
    public class RaceNotifierSettings
    {
        /// <summary>
        /// Hard cap on message presets. Init registers exactly this many bindable SimHub actions
        /// (SendMessage1..MaxMessages), so an ActionIndex outside 1..MaxMessages has no button.
        /// Fixing the pool at this size is what removes the old grow-at-runtime + restart dance.
        /// </summary>
        public const int MaxMessages = 10;

        /// <summary>Master switch. When false the dispatcher drops every send (the plugin stays loaded).</summary>
        public bool PluginEnabled { get; set; } = true;

        /// <summary>
        /// Master switch for AUTOMATIC sends only. Independent of <see cref="PluginEnabled"/> so you
        /// can silence every trigger mid-session without losing your bound button messages.
        /// Enforced in the trigger engine, never in the dispatcher — a button press must be unaffected.
        /// </summary>
        public bool AutoMessagesEnabled { get; set; } = true;

        // Replays and spectating are muted by default: a replay would otherwise re-broadcast every
        // flag and pit stop, and spectating would report another car's stops as your own.
        // Only honored where the game reader actually reports those states.
        public bool AllowAutoDuringReplay { get; set; } = false;
        public bool AllowAutoWhileSpectating { get; set; } = false;

        public string SenderName { get; set; } = "";
        public bool PrefixSenderName { get; set; } = true;

        public List<Destination> Destinations { get; set; } = new List<Destination>();

        /// <summary>Unlimited, user-created message presets. Replaces the old fixed slot array.</summary>
        public List<Preset> Presets { get; set; } = new List<Preset>();

        /// <summary>
        /// Make sure the lists exist and every preset has a valid, unique <see cref="Preset.ActionIndex"/>
        /// (>= 1). Does NOT pad/trim to any fixed count. Tolerant of null/legacy data.
        /// </summary>
        public void EnsureInitialized()
        {
            // Drop any null entries a malformed JSON could introduce - by REPLACING the list, never
            // by mutating it in place. This runs on the WPF thread (the settings panel calls it when
            // it opens) while the dispatcher may be enumerating the same list on SimHub's data
            // thread for an automatic send. An in-place RemoveAll there throws "Collection was
            // modified" on the data thread; swapping the reference lets any enumeration already in
            // flight finish safely against the old list.
            //
            // Only replace when there is actually something to drop, so the common case allocates
            // nothing and keeps the reference stable.
            if (Destinations == null)
                Destinations = new List<Destination>();
            else if (Destinations.Any(d => d == null))
                Destinations = Destinations.Where(d => d != null).ToList();

            if (Presets == null)
                Presets = new List<Preset>();
            else if (Presets.Any(p => p == null))
                Presets = Presets.Where(p => p != null).ToList();

            // Assign indices to presets that lack one (0) or collide with an earlier preset.
            var used = new HashSet<int>();
            foreach (var p in Presets)
            {
                // A JSON file containing "TargetDestinationIds": null deserializes to a null list -
                // the property initializer only runs at construction. The dispatcher calls
                // .Contains on it from a SimHub action callback that is NOT wrapped in try/catch,
                // so leaving it null throws straight into SimHub's input handling.
                if (p.TargetDestinationIds == null)
                    p.TargetDestinationIds = new List<string>();

                if (p.ActionIndex >= 1 && p.ActionIndex <= MaxMessages && used.Add(p.ActionIndex))
                    continue; // already valid, in range and unique
                p.ActionIndex = NextFreeActionIndex(used);
                used.Add(p.ActionIndex);
            }
        }

        /// <summary>True when another message can be added without exceeding <see cref="MaxMessages"/>.</summary>
        public bool CanAddPreset()
        {
            return Presets != null && Presets.Count < MaxMessages;
        }

        /// <summary>
        /// Lowest free index in 1..<see cref="MaxMessages"/> (gaps are reused), or 0 when every slot
        /// is taken. 0 keeps its existing meaning: "unassigned, has no bindable button". Pass an
        /// optional set of indices already claimed in the current pass to also avoid those.
        /// </summary>
        public int NextFreeActionIndex(HashSet<int> alsoReserved = null)
        {
            var taken = new HashSet<int>(
                Presets.Where(p => p != null && p.ActionIndex >= 1).Select(p => p.ActionIndex));
            if (alsoReserved != null)
                foreach (var i in alsoReserved) taken.Add(i);

            for (int candidate = 1; candidate <= MaxMessages; candidate++)
                if (!taken.Contains(candidate))
                    return candidate;
            return 0;
        }

    }
}

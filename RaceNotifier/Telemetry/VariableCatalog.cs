using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RaceNotifier.Settings;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// One message variable: its token (WITHOUT braces), a human description for the UI, and a pure
    /// resolver that reads a telemetry snapshot. Add a native variable by adding one entry below.
    /// </summary>
    public sealed class VariableEntry
    {
        public string Token { get; }
        public string Description { get; }
        public Func<TelemetrySnapshot, string> Resolve { get; }

        public VariableEntry(string token, string description, Func<TelemetrySnapshot, string> resolve)
        {
            Token = token;
            Description = description;
            Resolve = resolve;
        }
    }

    /// <summary>
    /// Single source of truth for message variables — drives BOTH MessageVariables.Render and the
    /// settings-UI variables block. Only {flag} ships today; more native variables are add-only here.
    /// Resolvers must be pure (read only the passed snapshot; never call SimHub APIs).
    /// </summary>
    public static class VariableCatalog
    {
        private static readonly VariableEntry[] _entries =
        {
            new VariableEntry(
                "flag",
                "current track flag (e.g. Yellow, Green, Checkered; \"none\" when clear)",
                s => ResolveFlag(s)),

            new VariableEntry(
                "lap",
                "current lap number (0 when the game isn't running)",
                s => s.GameRunning ? s.CurrentLap.ToString(CultureInfo.InvariantCulture) : "0"),

            new VariableEntry(
                "position",
                "current race position (0 when the game isn't running)",
                s => s.GameRunning ? s.Position.ToString(CultureInfo.InvariantCulture) : "0"),

            new VariableEntry(
                "laptime",
                "your last lap time, e.g. 1:32.456 (\"--\" before you complete a lap)",
                s => FormatLapTime(s.GameRunning ? s.LastLapTime : TimeSpan.Zero)),

            new VariableEntry(
                "fuel",
                "fuel or energy remaining, e.g. 12.3 (in the unit the game reports; \"--\" before the game is running)",
                s => s.GameRunning ? FormatFuel(s.Fuel) : "--"),

            new VariableEntry(
                "fuelpercent",
                "fuel or energy remaining as a whole percent of the tank, e.g. 47 (\"--\" before the game is running)",
                s => s.GameRunning
                    ? s.FuelPercent.ToString(CultureInfo.InvariantCulture)
                    : "--"),
        };

        /// <summary>
        /// Resolves {flag}. Prefers the game's own Flag_Name label, but falls back to naming
        /// whichever Flag_* bits are raised — iRacing sets Flag_Orange for a meatball while leaving
        /// Flag_Name blank, which used to render the message as "none" even though the trigger for
        /// that very flag had just fired.
        /// </summary>
        private static string ResolveFlag(TelemetrySnapshot s)
        {
            if (!s.GameRunning)
                return "none";
            if (!string.IsNullOrWhiteSpace(s.FlagName))
                return s.FlagName.Trim();
            return FlagKinds.Describe(s.FlagBits) ?? "none";
        }

        /// <summary>
        /// Formats a lap as m:ss.fff. Hand-rolled rather than TimeSpan.ToString(@"m\:ss\.fff"),
        /// which silently DROPS the hours component — a 1h01m lap would render as "1:02.003".
        /// Always invariant, so a decimal-comma locale can't produce "1:32,456".
        /// </summary>
        private static string FormatLapTime(TimeSpan lap)
        {
            if (lap <= TimeSpan.Zero)
                return "--";

            int totalMinutes = (int)lap.TotalMinutes;
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}:{1:00}.{2:000}",
                totalMinutes, lap.Seconds, lap.Milliseconds);
        }

        /// <summary>
        /// Formats fuel as one decimal, invariant culture so a decimal-comma locale cannot produce
        /// "12,3". A reader glitch reporting a negative value is clamped — an empty tank is 0, and
        /// a negative number in a team message would just be confusing.
        /// </summary>
        private static string FormatFuel(double fuel)
        {
            if (fuel < 0)
                fuel = 0;

            return fuel.ToString("0.0", CultureInfo.InvariantCulture);
        }

        // Array.AsReadOnly wraps the array in a ReadOnlyCollection, so callers can't cast back and mutate.
        private static readonly IReadOnlyList<VariableEntry> _entriesView = Array.AsReadOnly(_entries);

        /// <summary>Read-only view of the registered variables (for the UI to list).</summary>
        public static IReadOnlyList<VariableEntry> Entries => _entriesView;

        private static readonly Dictionary<string, VariableEntry> _byToken =
            _entries.ToDictionary(e => e.Token, StringComparer.OrdinalIgnoreCase);

        /// <summary>Resolve a token (case-insensitive, no braces) against a snapshot. False if unknown.</summary>
        public static bool TryResolve(string token, TelemetrySnapshot snapshot, out string value)
        {
            if (token != null && _byToken.TryGetValue(token, out var entry))
            {
                value = entry.Resolve(snapshot ?? TelemetrySnapshot.Empty) ?? "";
                return true;
            }
            value = null;
            return false;
        }
    }
}

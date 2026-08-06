using System;
using System.Globalization;
using System.Threading;
using RaceNotifier.Telemetry;
using Xunit;

namespace RaceNotifier.Tests
{
    public class MessageVariablesTests
    {
        private static TelemetrySnapshot Running(
            string flag = "Green", int lap = 1, int position = 1, string lastLap = null)
        {
            return new TelemetrySnapshot(true, flag, lap, position,
                lastLap == null ? TimeSpan.Zero : TimeSpan.Parse(lastLap));
        }

        private static string Render(string text, TelemetrySnapshot snapshot)
        {
            return MessageVariables.Render(text, snapshot);
        }

        // ---------- the new variables ----------

        [Fact]
        public void Laptime_FormatsAsMinutesSecondsMillis()
        {
            Assert.Equal("1:32.456", Render("{laptime}", Running(lastLap: "0:01:32.456")));
        }

        [Fact]
        public void Laptime_PadsSecondsAndMillis()
        {
            Assert.Equal("2:04.070", Render("{laptime}", Running(lastLap: "0:02:04.07")));
        }

        [Fact]
        public void Laptime_OverAnHour_DoesNotWrapBackToZero()
        {
            // The obvious TimeSpan.ToString(@"m\:ss\.fff") silently drops the hours component,
            // turning a 1h01m lap into "1:02.003". Endurance stints and pit-lane-limited laps in
            // some sims really do exceed an hour.
            Assert.Equal("61:02.003", Render("{laptime}", Running(lastLap: "1:01:02.003")));
        }

        [Fact]
        public void Laptime_Zero_RendersAPlaceholder()
        {
            Assert.Equal("--", Render("{laptime}", Running(lastLap: null)));
        }

        [Fact]
        public void Laptime_UsesInvariantCulture()
        {
            // A decimal-comma culture must not turn 1:32.456 into 1:32,456.
            var original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.Equal("1:32.456", Render("{laptime}", Running(lastLap: "0:01:32.456")));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Fact]
        public void Lap_RendersTheLapNumber()
        {
            Assert.Equal("Lap 12", Render("Lap {lap}", Running(lap: 12)));
        }

        [Fact]
        public void Position_RendersTheRacePosition()
        {
            Assert.Equal("P4", Render("P{position}", Running(position: 4)));
        }

        [Fact]
        public void AllVariablesTogether()
        {
            var snap = Running(flag: "Yellow", lap: 12, position: 4, lastLap: "0:01:32.456");

            Assert.Equal("Yellow, lap 12, P4, 1:32.456",
                Render("{flag}, lap {lap}, P{position}, {laptime}", snap));
        }

        // ---------- game not running ----------

        [Fact]
        public void GameNotRunning_RendersSafeDefaults()
        {
            Assert.Equal("none 0 0 --", Render("{flag} {lap} {position} {laptime}", TelemetrySnapshot.Empty));
        }

        // ---------- existing behavior, pinned so the new variables cannot regress it ----------

        [Fact]
        public void UnknownToken_IsLeftExactlyAsWritten()
        {
            Assert.Equal("{fuel}", Render("{fuel}", Running()));
        }

        [Fact]
        public void TokensAreCaseInsensitive()
        {
            Assert.Equal("12", Render("{LAP}", Running(lap: 12)));
        }

        [Fact]
        public void NullText_DoesNotThrow()
        {
            Assert.Null(Render(null, Running()));
        }

        [Fact]
        public void NullSnapshot_DoesNotThrow()
        {
            Assert.Equal("none", Render("{flag}", null));
        }

        [Fact]
        public void TextWithoutTokens_IsUnchanged()
        {
            Assert.Equal("Box this lap", Render("Box this lap", Running()));
        }

        // ---------- the catalog drives the settings-UI help text, so it must stay in sync ----------

        [Fact]
        public void EveryCatalogEntryResolves()
        {
            foreach (var entry in VariableCatalog.Entries)
            {
                string value;
                Assert.True(VariableCatalog.TryResolve(entry.Token, Running(), out value));
                Assert.NotNull(value);
            }
        }

        [Fact]
        public void CatalogListsTheFourSupportedVariables()
        {
            Assert.Equal(4, VariableCatalog.Entries.Count);
        }
    }
}

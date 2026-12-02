using System;
using System.Globalization;
using System.Threading;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using Xunit;

namespace RaceNotifier.Tests
{
    public class MessageVariablesTests
    {
        private static TelemetrySnapshot Running(
            string flag = "Green", int lap = 1, int position = 1, string lastLap = null,
            int flagBits = 0, double fuel = 12.3, int fuelPercent = 47)
        {
            return new TelemetrySnapshot(true, flag, lap, position,
                lastLap == null ? TimeSpan.Zero : TimeSpan.Parse(lastLap), flagBits,
                fuel, fuelPercent);
        }

        private static int Bits(params FlagKind[] flags)
        {
            int bits = 0;
            foreach (var f in flags) bits |= 1 << (int)f;
            return bits;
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

            Assert.Equal("Yellow, lap 12, P4, 1:32.456, 12.3, 47",
                Render("{flag}, lap {lap}, P{position}, {laptime}, {fuel}, {fuelpercent}", snap));
        }

        // ---------- fuel / energy ----------

        [Fact]
        public void Fuel_RendersOneDecimal()
        {
            Assert.Equal("12.3", Render("{fuel}", Running(fuel: 12.3)));
        }

        [Fact]
        public void Fuel_UsesInvariantCulture()
        {
            // Same rule as {laptime}: a decimal-comma locale must not produce "12,3".
            var original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.Equal("12.3", Render("{fuel}", Running(fuel: 12.3)));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Fact]
        public void Fuel_AnEmptyTank_RendersZeroNotAPlaceholder()
        {
            // 0 is a REAL value here (the tank is empty), unlike LastLapTime where 0 means "no lap
            // yet". Only "game not running" renders the placeholder.
            Assert.Equal("0.0", Render("{fuel}", Running(fuel: 0)));
        }

        [Fact]
        public void Fuel_ANegativeReading_IsClampedToZero()
        {
            // A reader glitch should not put "-0.3" in a team message.
            Assert.Equal("0.0", Render("{fuel}", Running(fuel: -0.3)));
        }

        [Fact]
        public void FuelPercent_RendersWholePercent()
        {
            Assert.Equal("47", Render("{fuelpercent}", Running(fuelPercent: 47)));
        }

        [Fact]
        public void Fuel_GameNotRunning_RendersAPlaceholder()
        {
            Assert.Equal("-- --", Render("{fuel} {fuelpercent}", TelemetrySnapshot.Empty));
        }

        // ---------- {flag} falls back to the individual flag bits ----------
        //
        // Found on the rig, 2026-08-06: a meatball flag in iRacing raised Flag_Orange (the trigger
        // fired correctly) but left Flag_Name blank, so the message read "Flag waved test -- none".
        // Flag_Name is a coarse per-game label and cannot be relied on to cover every flag.

        [Fact]
        public void Flag_PrefersTheGamesOwnLabel()
        {
            Assert.Equal("Yellow", Render("{flag}", Running(flag: "Yellow", flagBits: Bits(FlagKind.Orange))));
        }

        [Fact]
        public void Flag_FallsBackToTheRaisedFlagWhenTheLabelIsBlank()
        {
            Assert.Equal("Meatball", Render("{flag}", Running(flag: "", flagBits: Bits(FlagKind.Orange))));
        }

        [Theory]
        [InlineData(FlagKind.Green, "Green")]
        [InlineData(FlagKind.Yellow, "Yellow")]
        [InlineData(FlagKind.Blue, "Blue")]
        [InlineData(FlagKind.White, "White")]
        [InlineData(FlagKind.Black, "Black")]
        [InlineData(FlagKind.Orange, "Meatball")]
        [InlineData(FlagKind.Checkered, "Checkered")]
        [InlineData(FlagKind.Caution, "Caution")]
        [InlineData(FlagKind.TenToGo, "10 to go")]
        [InlineData(FlagKind.FiveToGo, "5 to go")]
        [InlineData(FlagKind.OneLapToGreen, "One lap to green")]
        public void Flag_NamesEveryFlagKind(FlagKind kind, string expected)
        {
            Assert.Equal(expected, Render("{flag}", Running(flag: "", flagBits: Bits(kind))));
        }

        [Fact]
        public void Flag_JoinsMultipleRaisedFlags()
        {
            Assert.Equal("Yellow + Meatball",
                Render("{flag}", Running(flag: "", flagBits: Bits(FlagKind.Yellow, FlagKind.Orange))));
        }

        [Fact]
        public void Flag_BlankLabelAndNoFlags_IsNone()
        {
            Assert.Equal("none", Render("{flag}", Running(flag: "", flagBits: 0)));
        }

        [Fact]
        public void Flag_NotRunning_IsNoneEvenWithStaleBits()
        {
            var stopped = new TelemetrySnapshot(false, "", 0, 0, TimeSpan.Zero, Bits(FlagKind.Yellow), 0, 0);
            Assert.Equal("none", Render("{flag}", stopped));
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
            // {fuel} used to be the example unknown token — it is a real variable now, so pin the
            // behavior with something that must never become one.
            Assert.Equal("{nosuchvar}", Render("{nosuchvar}", Running()));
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
        public void CatalogListsTheSixSupportedVariables()
        {
            Assert.Equal(6, VariableCatalog.Entries.Count);
        }
    }
}

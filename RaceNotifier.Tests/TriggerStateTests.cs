using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using Xunit;

namespace RaceNotifier.Tests
{
    public class TriggerStateTests
    {
        // --- PackFlags: the seven portable flags collapse into one bitmask so the engine can find
        //     every 0->1 edge with a single AND-NOT instead of seven comparisons.

        [Theory]
        [InlineData(FlagKind.Green)]
        [InlineData(FlagKind.Yellow)]
        [InlineData(FlagKind.Blue)]
        [InlineData(FlagKind.White)]
        [InlineData(FlagKind.Black)]
        [InlineData(FlagKind.Orange)]
        [InlineData(FlagKind.Checkered)]
        public void PackFlags_SetsOnlyTheBitForTheRaisedFlag(FlagKind raised)
        {
            int green = raised == FlagKind.Green ? 1 : 0;
            int yellow = raised == FlagKind.Yellow ? 1 : 0;
            int blue = raised == FlagKind.Blue ? 1 : 0;
            int white = raised == FlagKind.White ? 1 : 0;
            int black = raised == FlagKind.Black ? 1 : 0;
            int orange = raised == FlagKind.Orange ? 1 : 0;
            int checkered = raised == FlagKind.Checkered ? 1 : 0;

            int bits = TriggerState.PackFlags(green, yellow, blue, white, black, orange, checkered);

            Assert.Equal(1 << (int)raised, bits);
        }

        [Fact]
        public void PackFlags_NoFlags_IsZero()
        {
            Assert.Equal(0, TriggerState.PackFlags(0, 0, 0, 0, 0, 0, 0));
        }

        [Fact]
        public void PackFlags_TreatsAnyNonZeroAsSet()
        {
            // The native Flag_* members are Int32, not bool. Nothing guarantees the value is 1.
            int bits = TriggerState.PackFlags(0, 7, 0, 0, 0, 0, 0);

            Assert.Equal(1 << (int)FlagKind.Yellow, bits);
        }

        [Fact]
        public void HasFlag_ReadsTheBitBack()
        {
            var state = Running(flagBits: TriggerState.PackFlags(0, 1, 0, 0, 0, 0, 0));

            Assert.True(state.HasFlag(FlagKind.Yellow));
            Assert.False(state.HasFlag(FlagKind.Green));
        }

        // --- ClassifySession: SessionTypeName is game-specific free text, so this is a loose
        //     contains-test. It is the single place any per-game fix belongs.

        [Theory]
        [InlineData("Practice", SessionKind.Practice)]
        [InlineData("Open Practice", SessionKind.Practice)]
        [InlineData("Free Practice 1", SessionKind.Practice)]
        [InlineData("PRACTICE", SessionKind.Practice)]
        [InlineData("Qualify", SessionKind.Qualifying)]
        [InlineData("Lone Qualify", SessionKind.Qualifying)]
        [InlineData("Open Qualify", SessionKind.Qualifying)]
        [InlineData("QUALIFYING", SessionKind.Qualifying)]
        [InlineData("Race", SessionKind.Race)]
        [InlineData("RACE", SessionKind.Race)]
        [InlineData("Race 1", SessionKind.Race)]
        [InlineData("Race2", SessionKind.Race)]
        [InlineData("Warmup", SessionKind.Other)]
        [InlineData("Hotlap", SessionKind.Other)]
        [InlineData("Offline Testing", SessionKind.Other)]
        [InlineData("Something Nobody Predicted", SessionKind.Other)]
        [InlineData("", SessionKind.Other)]
        [InlineData(null, SessionKind.Other)]
        public void ClassifySession_BucketsTheGamesSessionName(string name, SessionKind expected)
        {
            Assert.Equal(expected, TriggerState.ClassifySession(name));
        }

        // --- Stopped: the engine evaluates this every tick while the game is closed, so it must be
        //     safe to construct and read without any null handling at the call site.

        [Fact]
        public void Stopped_IsNotRunning_AndHasNoNullSessionName()
        {
            Assert.False(TriggerState.Stopped.GameRunning);
            Assert.NotNull(TriggerState.Stopped.SessionTypeName);
        }

        [Fact]
        public void Constructor_NormalizesANullSessionName()
        {
            Assert.NotNull(Running(sessionTypeName: null).SessionTypeName);
        }

        internal static TriggerState Running(
            System.Guid sessionId = default(System.Guid),
            string sessionTypeName = "Race",
            SessionKind session = SessionKind.Race,
            bool isReplay = false,
            bool isSpectating = false,
            int flagBits = 0,
            int inPitLane = 0,
            System.TimeSpan bestLapTime = default(System.TimeSpan),
            double speedKmh = 0,
            int inPitBox = 0,
            int currentLap = 1)
        {
            return new TriggerState(true, sessionId, sessionTypeName, session,
                                    isReplay, isSpectating, flagBits, inPitLane, bestLapTime,
                                    speedKmh, inPitBox, currentLap);
        }
    }
}

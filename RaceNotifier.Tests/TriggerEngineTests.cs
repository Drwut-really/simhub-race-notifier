using System;
using System.Collections.Generic;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using Xunit;

namespace RaceNotifier.Tests
{
    public class TriggerEngineTests
    {
        private readonly TriggerEngine _engine = new TriggerEngine();
        private readonly List<int> _fired = new List<int>();

        private static readonly Guid SessionA = new Guid("11111111-1111-1111-1111-111111111111");
        private static readonly Guid SessionB = new Guid("22222222-2222-2222-2222-222222222222");

        // ---------- helpers ----------

        private static int Bits(params FlagKind[] flags)
        {
            int bits = 0;
            foreach (var f in flags) bits |= 1 << (int)f;
            return bits;
        }

        /// <summary>
        /// Defaults to a car that is already driving, so most tests don't have to think about the
        /// has-moved latch. Tests about getting into the car pass speedKmh: 0 explicitly.
        /// </summary>
        private static TriggerState State(
            int flagBits = 0,
            int inPitLane = 0,
            string bestLap = null,
            Guid session = default(Guid),
            string sessionTypeName = "Race",
            SessionKind sessionKind = SessionKind.Race,
            bool isReplay = false,
            bool isSpectating = false,
            double speedKmh = 120,
            int inPitBox = 0,
            int currentLap = 1)
        {
            return new TriggerState(
                true,
                session == default(Guid) ? SessionA : session,
                sessionTypeName,
                sessionKind,
                isReplay,
                isSpectating,
                flagBits,
                inPitLane,
                bestLap == null ? TimeSpan.Zero : TimeSpan.Parse(bestLap),
                speedKmh,
                inPitBox,
                currentLap);
        }

        private static TriggerPlan Plan(params Preset[] presets)
        {
            var s = new RaceNotifierSettings { AutoMessagesEnabled = true };
            foreach (var p in presets) s.Presets.Add(p);
            return TriggerPlan.Build(s);
        }

        /// <summary>A rule that is allowed to fire in every session, so session filtering is opt-in per test.</summary>
        private static Preset Rule(int actionIndex, TriggerKind kind, FlagKind flag = FlagKind.Yellow)
        {
            return new Preset
            {
                ActionIndex = actionIndex,
                Enabled = true,
                Trigger = kind,
                TriggerFlag = flag,
                FireInPractice = true,
                FireInQualifying = true,
                FireInRace = true,
                FireInOther = true
            };
        }

        private int Tick(TriggerState state, TriggerPlan plan)
        {
            return _engine.Evaluate(state, plan, _fired);
        }

        /// <summary>Takes the baseline sample so a test can start from a known armed state.</summary>
        private void Arm(TriggerPlan plan, TriggerState baseline)
        {
            Assert.Equal(0, Tick(baseline, plan));
        }

        // ---------- arming: the first sample must never fire ----------

        [Fact]
        public void FirstSample_AlreadyInThePitLane_DoesNotFire()
        {
            // You load into your pit box, so IsInPitLane is ALREADY 1 on the very first sample.
            // Announcing "entering pit" here is the single most obvious way this feature could
            // embarrass you in front of your team.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));

            Assert.Equal(0, Tick(State(inPitLane: 1), plan));
        }

        [Fact]
        public void FirstSample_YellowAlreadyOut_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
        }

        [Fact]
        public void FirstSample_BestLapAlreadySet_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));

            Assert.Equal(0, Tick(State(bestLap: "0:01:32.456"), plan));
        }

        [Fact]
        public void SecondSample_NothingChanged_FiresNothing()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit), Rule(2, TriggerKind.Flag));
            Arm(plan, State());

            Assert.Equal(0, Tick(State(), plan));
        }

        [Fact]
        public void IsArmed_FollowsTheGameRunningState()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Assert.False(_engine.IsArmed);

            Tick(State(), plan);
            Assert.True(_engine.IsArmed);

            Tick(TriggerState.Stopped, plan);
            Assert.False(_engine.IsArmed);
        }

        [Fact]
        public void GameStops_ThenRestartsMidPitLane_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0));

            Tick(TriggerState.Stopped, plan);

            Assert.Equal(0, Tick(State(inPitLane: 1), plan));
        }

        [Fact]
        public void SessionIdChanges_NextSampleDoesNotFire_EvenWithALiveEdge()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State(session: SessionA, flagBits: 0));

            Assert.Equal(0, Tick(State(session: SessionB, flagBits: Bits(FlagKind.Yellow)), plan));
        }

        [Fact]
        public void SessionTypeNameChanges_NextSampleDoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State(sessionTypeName: "Practice", sessionKind: SessionKind.Practice));

            Assert.Equal(0, Tick(
                State(sessionTypeName: "Race", flagBits: Bits(FlagKind.Yellow)), plan));
        }

        [Fact]
        public void Reset_MakesTheNextSampleABaselineAgain()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());

            _engine.Reset();

            Assert.False(_engine.IsArmed);
            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
        }

        // ---------- flags ----------

        [Fact]
        public void Yellow_RisesFromZero_Fires()
        {
            var plan = Plan(Rule(3, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());

            Assert.Equal(1, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
            Assert.Equal(3, _fired[0]);
        }

        [Fact]
        public void Yellow_StaysOut_FiresExactlyOnce()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());
            int yellow = Bits(FlagKind.Yellow);

            Assert.Equal(1, Tick(State(flagBits: yellow), plan));
            Assert.Equal(0, Tick(State(flagBits: yellow), plan));
            Assert.Equal(0, Tick(State(flagBits: yellow), plan));
        }

        [Fact]
        public void Yellow_Clearing_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State(flagBits: Bits(FlagKind.Yellow)));

            Assert.Equal(0, Tick(State(flagBits: 0), plan));
        }

        [Fact]
        public void Yellow_ComingBackOut_FiresAgain()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());
            int yellow = Bits(FlagKind.Yellow);

            Assert.Equal(1, Tick(State(flagBits: yellow), plan));
            Assert.Equal(0, Tick(State(flagBits: 0), plan));
            Assert.Equal(1, Tick(State(flagBits: yellow), plan));
        }

        [Fact]
        public void YellowRule_IgnoresAGreenEdge()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Green)), plan));
        }

        [Fact]
        public void TwoFlagsRisingInOneTick_FireBothMatchingRules()
        {
            var plan = Plan(
                Rule(1, TriggerKind.Flag, FlagKind.Yellow),
                Rule(2, TriggerKind.Flag, FlagKind.Blue));
            Arm(plan, State());

            Assert.Equal(2, Tick(State(flagBits: Bits(FlagKind.Yellow, FlagKind.Blue)), plan));
            Assert.Contains(1, _fired);
            Assert.Contains(2, _fired);
        }

        [Fact]
        public void TwoRulesOnTheSameFlag_BothFire()
        {
            var plan = Plan(
                Rule(1, TriggerKind.Flag, FlagKind.Checkered),
                Rule(2, TriggerKind.Flag, FlagKind.Checkered));
            Arm(plan, State());

            Assert.Equal(2, Tick(State(flagBits: Bits(FlagKind.Checkered)), plan));
        }

        [Fact]
        public void IRacingOnlyFlags_RideTheSameMask()
        {
            // The raw reader ORs these bits in; the engine cannot tell them from normalized ones.
            var plan = Plan(Rule(7, TriggerKind.Flag, FlagKind.Caution));
            Arm(plan, State());

            Assert.Equal(1, Tick(State(flagBits: Bits(FlagKind.Caution)), plan));
            Assert.Equal(7, _fired[0]);
        }

        [Fact]
        public void TenToGoRule_IgnoresAYellowEdge()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.TenToGo));
            Arm(plan, State());

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
        }

        // ---------- pit lane, with debounce ----------

        [Fact]
        public void EnteringPit_FiresOnceTheValueHasSettled()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void LeavingPit_FiresOnceTheValueHasSettled()
        {
            var plan = Plan(Rule(2, TriggerKind.LeavingPit));
            Arm(plan, State(inPitLane: 1));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 0), plan);

            Assert.Equal(1, total);
            Assert.Equal(2, _fired[0]);
        }

        [Fact]
        public void PitLane_SingleFrameGlitch_DoesNotFire()
        {
            // A tow, reset or teleport can flip IsInPitLane for a frame in several games.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0));

            int total = Tick(State(inPitLane: 1), plan);
            total += Tick(State(inPitLane: 0), plan);
            total += Tick(State(inPitLane: 0), plan);
            total += Tick(State(inPitLane: 0), plan);

            Assert.Equal(0, total);
        }

        // --- getting INTO the car is not entering the pit lane -------------------------------
        //
        // Found on the rig, 2026-08-06. iRacing reports the game as running while you are still on
        // the garage screen with IsInPitLane = 0. Climbing into the car flips it to 1, which is a
        // genuine rising edge and is indistinguishable from driving into the pit lane by that
        // signal alone — so every session started with a bogus "Entering pit" message to the team.
        //
        // The discriminator is that you cannot ENTER the pit lane without having driven: an entry
        // only counts once the car has actually moved this session.

        [Fact]
        public void GettingIntoTheCar_DoesNotFireEnteringPit()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, speedKmh: 0));   // garage screen: running, not in pit lane

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                total += Tick(State(inPitLane: 1, speedKmh: 0), plan);   // now sat in the pit box

            Assert.Equal(0, total);
        }

        [Fact]
        public void DrivingOutOfTheBox_StillFiresLeavingPit()
        {
            // The bogus entry is suppressed, but pulling away is a real event and must still fire.
            var plan = Plan(Rule(2, TriggerKind.LeavingPit));
            Arm(plan, State(inPitLane: 0, speedKmh: 0));
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 1, speedKmh: 0), plan);

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 0, speedKmh: 40), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void AfterDrivingOut_ComingBackIn_FiresEnteringPit()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, speedKmh: 0));

            // get in the car (suppressed)
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 1, speedKmh: 0), plan);
            // drive out onto the track
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 0, speedKmh: 90), plan);

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, speedKmh: 55), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void StartingOnTrackAndDrivingStraightIn_FiresEnteringPit()
        {
            // A rolling start, or joining a session already on track: never in the pit lane, but
            // clearly moving, so the very first entry must count.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, speedKmh: 150));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, speedKmh: 55), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void TheHasMovedLatchResetsOnANewSession()
        {
            // Otherwise "I drove in session 1" would license a bogus entry in session 2.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(session: SessionA, inPitLane: 0, speedKmh: 150));

            Tick(State(session: SessionB, inPitLane: 0, speedKmh: 0), plan); // rearm, new session

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                total += Tick(State(session: SessionB, inPitLane: 1, speedKmh: 0), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void CreepingInTheBoxDoesNotCountAsHavingDriven()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, speedKmh: 0));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                total += Tick(State(inPitLane: 1, speedKmh: TriggerEngine.MovingSpeedKmh - 1), plan);

            Assert.Equal(0, total);
        }

        // --- a reset/tow to the pits is not driving into the pit lane ------------------------
        //
        // Found on the rig, 2026-08-06. "Reset to pits" teleports the car straight into its box,
        // so IsInPitLane goes 0->1 exactly as it would if you had driven in - and the car really
        // was moving beforehand, so the has-moved latch is set and does not help.
        //
        // The discriminator is the pit BOX. Driving in passes through "in the pit lane, not yet in
        // my box"; a teleport lands in both at the same instant.

        [Fact]
        public void ResettingToThePitsWhileMoving_DoesNotFireEnteringPit()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));   // out on track, flying

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 0), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void ResettingToThePits_WithSpeedStillReportedForAFrame_DoesNotFire()
        {
            // The rig showed the pre-reset speed persisting for a frame or two after the teleport,
            // which is why speed alone cannot carry this.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));

            int total = 0;
            total += Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 180), plan);
            total += Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 120), plan);
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 0), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void DrivingIntoThePitLane_FiresBeforeReachingTheBox()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 0, speedKmh: 55), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void ArrivingInTheBoxAfterDrivingIn_DoesNotFireASecondTime()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                Tick(State(inPitLane: 1, inPitBox: 0, speedKmh: 55), plan);

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples + 3; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 0), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void AfterAResetToPits_DrivingOutStillFiresLeavingPit()
        {
            // You genuinely are leaving the pits, so this must still work.
            var plan = Plan(Rule(2, TriggerKind.LeavingPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 0), plan);

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 0, inPitBox: 0, speedKmh: 60), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void AfterAResetToPits_DrivingOutAndBackIn_FiresEnteringPit()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 1, inPitBox: 1, speedKmh: 0), plan);   // reset (suppressed)
            for (int i = 0; i < TriggerEngine.PitStableSamples + 2; i++)
                Tick(State(inPitLane: 0, inPitBox: 0, speedKmh: 90), plan);  // drive out

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 0, speedKmh: 55), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void AGameThatNeverReportsThePitBox_StillFiresEnteringPit()
        {
            // Not every reader populates IsInPit. Where it stays 0, this guard must be inert
            // rather than silently disabling the trigger for that whole sim.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, inPitBox: 0, speedKmh: 180));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, inPitBox: 0, speedKmh: 0), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void PitLane_GlitchThenARealEntry_FiresExactlyOnce()
        {
            // 0,1,1,0,1,1,1 - a nearly-settled false start, then the real thing. The interrupted
            // run must reset the counter, and the real transition must still fire once.
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0));

            int total = 0;
            foreach (int pit in new[] { 1, 1, 0, 1, 1, 1 })
                total += Tick(State(inPitLane: pit), plan);

            Assert.Equal(1, total);
        }

        [Fact]
        public void PitLane_InAndStraightBackOut_FiresBothEdgesOnce()
        {
            var plan = Plan(
                Rule(1, TriggerKind.EnteringPit),
                Rule(2, TriggerKind.LeavingPit));
            Arm(plan, State(inPitLane: 0));

            var order = new List<int>();
            foreach (int pit in new[] { 1, 1, 1, 0, 0, 0 })
            {
                Tick(State(inPitLane: pit), plan);
                order.AddRange(_fired);
            }

            Assert.Equal(new[] { 1, 2 }, order);
        }

        [Fact]
        public void EnteringPitRule_DoesNotFireOnExit()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 1));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 0), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void PitLane_TreatsAnyNonZeroAsInLane()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 3), plan);

            Assert.Equal(1, total);
        }

        // ---------- fastest lap ----------

        [Fact]
        public void FirstTimedLapOfTheSession_DoesNotFire()
        {
            // Decision: only an IMPROVEMENT on a best you already had counts.
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: null));

            Assert.Equal(0, Tick(State(bestLap: "0:01:32.456"), plan));
        }

        [Fact]
        public void BeatingYourOwnBest_Fires()
        {
            var plan = Plan(Rule(5, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(1, Tick(State(bestLap: "0:01:31.900"), plan));
            Assert.Equal(5, _fired[0]);
        }

        [Fact]
        public void BestUnchangedOverManyTicks_FiresOnce()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(1, Tick(State(bestLap: "0:01:31.900"), plan));
            Assert.Equal(0, Tick(State(bestLap: "0:01:31.900"), plan));
            Assert.Equal(0, Tick(State(bestLap: "0:01:31.900"), plan));
        }

        [Fact]
        public void AnUnchangedBest_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(0, Tick(State(bestLap: "0:01:32.456"), plan));
        }

        [Fact]
        public void ABestThatGotWorse_DoesNotFire()
        {
            // Shouldn't happen, but a reader that recomputes the session best upward must not be
            // read as an improvement.
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(0, Tick(State(bestLap: "0:01:35.000"), plan));
        }

        /// <summary>
        /// A single unusable sample must not poison the baseline. If a transient 0 overwrote the
        /// stored best, the NEXT genuine personal best would be silently swallowed - the trigger
        /// would just stop working for the rest of the session with no visible cause.
        /// </summary>
        [Fact]
        public void ATransientZero_DoesNotSwallowTheNextPersonalBest()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(0, Tick(State(bestLap: null), plan));          // blip
            Assert.Equal(1, Tick(State(bestLap: "0:01:31.900"), plan)); // real PB, must still fire
        }

        [Fact]
        public void ATransientSentinel_DoesNotSwallowTheNextPersonalBest()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(0, Tick(State(bestLap: "1.00:00:00"), plan));
            Assert.Equal(1, Tick(State(bestLap: "0:01:31.900"), plan));
        }

        [Fact]
        public void BestResetToZero_DoesNotFire()
        {
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "0:01:32.456"));

            Assert.Equal(0, Tick(State(bestLap: null), plan));
        }

        [Fact]
        public void ASentinelBestOverAnHour_IsIgnored()
        {
            // Some game readers park an absurd placeholder in BestLapTime until a lap is set.
            var plan = Plan(Rule(1, TriggerKind.FastestLap));
            Arm(plan, State(bestLap: "1.00:00:00"));

            Assert.Equal(0, Tick(State(bestLap: "0:01:32.456"), plan));
        }

        // ---------- lap completed ----------

        [Fact]
        public void FirstSample_MidRaceLapCount_DoesNotFire()
        {
            // You load into a session already in progress, so the counter is already high on the
            // very first sample. None of those laps were completed by us watching.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));

            Assert.Equal(0, Tick(State(currentLap: 23), plan));
        }

        [Fact]
        public void CompletingALap_Fires()
        {
            var plan = Plan(Rule(3, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 4));

            Assert.Equal(1, Tick(State(currentLap: 5), plan));
            Assert.Equal(3, _fired[0]);
        }

        [Fact]
        public void LapCounterUnchanged_FiresNothing()
        {
            // The whole point of an edge: the counter only moves at the line, so every other
            // sample of the lap is a no-op. Mirrors the flag rule — fire on the change, not the state.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 4));

            Assert.Equal(0, Tick(State(currentLap: 4), plan));
            Assert.Equal(0, Tick(State(currentLap: 4), plan));
        }

        [Fact]
        public void EachCompletedLap_FiresAgain()
        {
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 1));

            Assert.Equal(1, Tick(State(currentLap: 2), plan));
            Assert.Equal(1, Tick(State(currentLap: 3), plan));
        }

        [Fact]
        public void LapCounterRewinds_DoesNotFire()
        {
            // Shouldn't happen within a session, but a reader that rewinds the counter (restart,
            // warp-back) must not be read as a completed lap. The rewind re-baselines silently,
            // and re-advancing past the same number afterwards is just the counter recovering.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 12));

            Assert.Equal(0, Tick(State(currentLap: 11), plan));
        }

        [Fact]
        public void MultiLapJump_FiresOnce()
        {
            // Crossing the line after a long disconnect can advance the counter by several laps
            // at once. It is still one crossing observed, so it sends one message.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 1));

            Assert.Equal(1, Tick(State(currentLap: 6), plan));
        }

        [Fact]
        public void LapCompleted_FiresEvenWhenTheLapTimeIsMissing()
        {
            // The lap counter is the source of truth, not BestLapTime: an unclean or out lap can
            // complete without the game recording a usable time. The message's {laptime} will
            // render "--" in that case, but the lap itself still happened.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(currentLap: 1));

            Assert.Equal(1, Tick(State(bestLap: null, currentLap: 2), plan));
        }

        [Fact]
        public void LapCountFromAnotherSession_DoesNotFire()
        {
            // Covered generically by re-arming on a session change, but worth pinning: joining a
            // race already on lap 30 must not announce lap 30 as newly completed.
            var plan = Plan(Rule(1, TriggerKind.LapCompleted));
            Arm(plan, State(session: SessionA, currentLap: 1));

            Assert.Equal(0, Tick(State(session: SessionB, currentLap: 30), plan));
        }

        /// <summary>And for the lap-counter baseline — same contract as flags, pit and best lap.</summary>
        [Fact]
        public void SuppressedLapEdge_IsNotReplayedWhenTheGateOpens()
        {
            var off = new RaceNotifierSettings { AutoMessagesEnabled = false };
            off.Presets.Add(Rule(1, TriggerKind.LapCompleted));
            var suppressed = TriggerPlan.Build(off);

            var on = new RaceNotifierSettings { AutoMessagesEnabled = true };
            on.Presets.Add(Rule(1, TriggerKind.LapCompleted));
            var allowed = TriggerPlan.Build(on);

            Arm(suppressed, State(currentLap: 7));
            Assert.Equal(0, Tick(State(currentLap: 8), suppressed));

            Assert.Equal(0, Tick(State(currentLap: 8), allowed));
        }

        // ---------- global gates ----------

        [Fact]
        public void AutoMessagesDisabled_FiresNothing()
        {
            var s = new RaceNotifierSettings { AutoMessagesEnabled = false };
            s.Presets.Add(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            var plan = TriggerPlan.Build(s);
            Arm(plan, State());

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
        }

        /// <summary>
        /// The baseline must advance even while a gate is suppressing sends. Otherwise a flag that
        /// came out while you had automatic messages off would fire the instant you turned them
        /// back on, reporting something that happened minutes ago.
        /// </summary>
        [Fact]
        public void SuppressedEdge_IsNotReplayedWhenTheGateOpens()
        {
            var off = new RaceNotifierSettings { AutoMessagesEnabled = false };
            off.Presets.Add(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            var suppressed = TriggerPlan.Build(off);

            var on = new RaceNotifierSettings { AutoMessagesEnabled = true };
            on.Presets.Add(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            var allowed = TriggerPlan.Build(on);

            int yellow = Bits(FlagKind.Yellow);
            Arm(suppressed, State());
            Assert.Equal(0, Tick(State(flagBits: yellow), suppressed));

            Assert.Equal(0, Tick(State(flagBits: yellow), allowed));
        }

        /// <summary>Same baseline contract as the flag case, but for the pit debounce state.</summary>
        [Fact]
        public void SuppressedPitEdge_IsNotReplayedWhenTheGateOpens()
        {
            var off = new RaceNotifierSettings { AutoMessagesEnabled = false };
            off.Presets.Add(Rule(1, TriggerKind.EnteringPit));
            var suppressed = TriggerPlan.Build(off);

            var on = new RaceNotifierSettings { AutoMessagesEnabled = true };
            on.Presets.Add(Rule(1, TriggerKind.EnteringPit));
            var allowed = TriggerPlan.Build(on);

            Arm(suppressed, State(inPitLane: 0));
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                Assert.Equal(0, Tick(State(inPitLane: 1), suppressed));

            Assert.Equal(0, Tick(State(inPitLane: 1), allowed));
        }

        /// <summary>And for the best-lap baseline.</summary>
        [Fact]
        public void SuppressedBestLapEdge_IsNotReplayedWhenTheGateOpens()
        {
            var off = new RaceNotifierSettings { AutoMessagesEnabled = false };
            off.Presets.Add(Rule(1, TriggerKind.FastestLap));
            var suppressed = TriggerPlan.Build(off);

            var on = new RaceNotifierSettings { AutoMessagesEnabled = true };
            on.Presets.Add(Rule(1, TriggerKind.FastestLap));
            var allowed = TriggerPlan.Build(on);

            Arm(suppressed, State(bestLap: "0:01:32.456"));
            Assert.Equal(0, Tick(State(bestLap: "0:01:31.900"), suppressed));

            Assert.Equal(0, Tick(State(bestLap: "0:01:31.900"), allowed));
        }

        [Fact]
        public void Replay_IsSuppressedByDefault()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State(isReplay: true));

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow), isReplay: true), plan));
        }

        [Fact]
        public void Replay_FiresWhenExplicitlyAllowed()
        {
            var s = new RaceNotifierSettings { AutoMessagesEnabled = true, AllowAutoDuringReplay = true };
            s.Presets.Add(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            var plan = TriggerPlan.Build(s);
            Arm(plan, State(isReplay: true));

            Assert.Equal(1, Tick(State(flagBits: Bits(FlagKind.Yellow), isReplay: true), plan));
        }

        [Fact]
        public void Spectating_IsSuppressedByDefault()
        {
            var plan = Plan(Rule(1, TriggerKind.EnteringPit));
            Arm(plan, State(inPitLane: 0, isSpectating: true));

            int total = 0;
            for (int i = 0; i < TriggerEngine.PitStableSamples; i++)
                total += Tick(State(inPitLane: 1, isSpectating: true), plan);

            Assert.Equal(0, total);
        }

        [Fact]
        public void Spectating_FiresWhenExplicitlyAllowed()
        {
            var s = new RaceNotifierSettings { AutoMessagesEnabled = true, AllowAutoWhileSpectating = true };
            s.Presets.Add(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            var plan = TriggerPlan.Build(s);
            Arm(plan, State(isSpectating: true));

            Assert.Equal(1, Tick(State(flagBits: Bits(FlagKind.Yellow), isSpectating: true), plan));
        }

        // ---------- session filtering ----------

        [Fact]
        public void RaceOnlyRule_StaysSilentInPractice()
        {
            var preset = Rule(1, TriggerKind.Flag, FlagKind.Yellow);
            preset.FireInPractice = false;
            preset.FireInQualifying = false;
            preset.FireInOther = false;
            var plan = Plan(preset);
            Arm(plan, State(sessionKind: SessionKind.Practice));

            Assert.Equal(0, Tick(
                State(flagBits: Bits(FlagKind.Yellow), sessionKind: SessionKind.Practice), plan));
        }

        [Fact]
        public void RaceOnlyRule_FiresInARace()
        {
            var preset = Rule(1, TriggerKind.Flag, FlagKind.Yellow);
            preset.FireInPractice = false;
            preset.FireInQualifying = false;
            preset.FireInOther = false;
            var plan = Plan(preset);
            Arm(plan, State(sessionKind: SessionKind.Race));

            Assert.Equal(1, Tick(
                State(flagBits: Bits(FlagKind.Yellow), sessionKind: SessionKind.Race), plan));
        }

        [Fact]
        public void AllSessionsTicked_FiresInOther()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State(sessionKind: SessionKind.Other));

            Assert.Equal(1, Tick(
                State(flagBits: Bits(FlagKind.Yellow), sessionKind: SessionKind.Other), plan));
        }

        [Fact]
        public void NoSessionsTicked_NeverFires()
        {
            var preset = Rule(1, TriggerKind.Flag, FlagKind.Yellow);
            preset.FireInPractice = false;
            preset.FireInQualifying = false;
            preset.FireInRace = false;
            preset.FireInOther = false;
            var plan = Plan(preset);
            Arm(plan, State());

            Assert.Equal(0, Tick(State(flagBits: Bits(FlagKind.Yellow)), plan));
        }

        // ---------- contract ----------

        [Fact]
        public void EmptyPlan_FiresNothingButStillArms()
        {
            var plan = Plan();

            Assert.Equal(0, Tick(State(), plan));
            Assert.True(_engine.IsArmed);
        }

        [Fact]
        public void NullPlan_DoesNotThrowAndStillArms()
        {
            Assert.Equal(0, Tick(State(), null));
            Assert.True(_engine.IsArmed);
        }

        [Fact]
        public void Evaluate_ClearsTheCallerBufferEachTick()
        {
            var plan = Plan(Rule(1, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());
            _fired.Add(999);

            Tick(State(flagBits: Bits(FlagKind.Yellow)), plan);

            Assert.Equal(new[] { 1 }, _fired);
        }

        [Fact]
        public void Evaluate_ReturnValueMatchesTheBufferCount()
        {
            var plan = Plan(
                Rule(1, TriggerKind.Flag, FlagKind.Yellow),
                Rule(2, TriggerKind.Flag, FlagKind.Yellow));
            Arm(plan, State());

            int returned = Tick(State(flagBits: Bits(FlagKind.Yellow)), plan);

            Assert.Equal(2, returned);
            Assert.Equal(_fired.Count, returned);
        }
    }
}

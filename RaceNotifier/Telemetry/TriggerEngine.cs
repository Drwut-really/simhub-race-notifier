using System;
using System.Collections.Generic;
using RaceNotifier.Settings;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// Pure edge detection for automatic sends. Owns ONLY the previous-sample baseline: it calls no
    /// SimHub API, reads no clock, logs nothing and allocates nothing per tick.
    ///
    /// NOT thread-safe, by design — there is exactly one instance and only SimHub's data thread
    /// touches it.
    /// </summary>
    public sealed class TriggerEngine
    {
        /// <summary>
        /// IsInPitLane can flicker for a frame or two on a tow, reset or teleport in several games.
        /// A pit value must hold for this many consecutive samples before its edge counts.
        /// 3 samples is roughly 50 ms at SimHub's ~60 Hz — imperceptible, but enough to swallow a
        /// one-frame glitch that would otherwise announce a pit stop that never happened.
        /// </summary>
        public const int PitStableSamples = 3;

        /// <summary>
        /// Road speed above which the car counts as having actually driven. Well under any pit
        /// speed limit, but comfortably above the crawl of a car being placed in its box.
        /// </summary>
        public const double MovingSpeedKmh = 5.0;

        private bool _armed;
        private Guid _sessionId;
        private string _sessionType = "";
        private int _prevFlagBits;
        private TimeSpan _prevBestLap;
        private int _prevCurrentLap;

        // Pit debounce: _pitStable is the settled value edges are measured against; _pitCandidate
        // is the value currently trying to become settled.
        private int _pitStable;
        private int _pitCandidate;
        private int _pitStableCount;

        // True once the car has actually driven this session. See the entering-pit guard below.
        private bool _hasMoved;

        /// <summary>False until a baseline sample has been taken. The first sample never fires.</summary>
        public bool IsArmed { get { return _armed; } }

        /// <summary>Drops the baseline; the next Evaluate re-arms silently without firing.</summary>
        public void Reset()
        {
            _armed = false;
        }

        /// <summary>
        /// Advance one sample. CLEARS <paramref name="fired"/>, appends the ActionIndexes that should
        /// send now, and returns how many were appended. <paramref name="fired"/> is caller-owned and
        /// reused across ticks so the hot path allocates nothing.
        /// </summary>
        public int Evaluate(TriggerState state, TriggerPlan plan, List<int> fired)
        {
            if (fired == null) throw new ArgumentNullException("fired");
            fired.Clear();

            // Game closed, in a menu, or between sessions: drop the baseline so that whatever the
            // world looks like when it comes back is treated as a fresh starting point.
            if (!state.GameRunning)
            {
                _armed = false;
                return 0;
            }

            // First sample, or a different session. Record the world as-is and fire nothing. This is
            // what stops "entering pit" from firing just because you loaded into your pit box.
            if (!_armed
                || state.SessionId != _sessionId
                || !string.Equals(state.SessionTypeName, _sessionType, StringComparison.Ordinal))
            {
                Rearm(state);
                return 0;
            }

            int pit = Normalize(state.InPitLane);

            // Every 0->1 flag edge in one operation, iRacing-only bits included.
            int flagRises = state.FlagBits & ~_prevFlagBits;

            if (state.SpeedKmh >= MovingSpeedKmh)
                _hasMoved = true;

            bool pitSettled = AdvancePitDebounce(pit);

            // Entering the pit lane requires having driven first. Some games (iRacing) report the
            // game as running while you are still on the garage screen with IsInPitLane = 0, so
            // simply CLIMBING INTO the car raises a 0->1 edge that looks exactly like a pit entry.
            // You cannot enter the pit lane without having moved, so that is the discriminator.
            // Leaving is deliberately NOT gated: pulling out of the box is a real event, and it is
            // the moment the car starts moving anyway.
            // A reset or tow teleports the car straight into its box, so IsInPitLane rises exactly
            // as it would if you had driven in - and you really were moving beforehand, so the
            // has-moved latch does not help. Driving in passes through "in the lane, not yet in my
            // box"; a teleport lands in both at once. Where a game never reports the box this is
            // simply always 0, so the guard is inert rather than disabling the trigger.
            bool teleportedIntoBox = Normalize(state.InPitBox) != 0;

            bool enteringPit = pitSettled && _pitStable != 0 && _hasMoved && !teleportedIntoBox;
            bool leavingPit = pitSettled && _pitStable == 0;

            bool bestImproved = IsUsableLap(state.BestLapTime)
                                && IsUsableLap(_prevBestLap)
                                && state.BestLapTime < _prevBestLap;

            // A rise in the lap number is a completed lap. Deliberately ">" and not "!=": if a
            // reader ever rewinds the counter mid-session (restart, warp-back), that is not a lap
            // you completed, so it updates the baseline silently instead of firing. A jump of
            // several laps (crossing the line after a long disconnect) still counts as one.
            bool lapCompleted = state.CurrentLap > _prevCurrentLap;

            // Advance the baseline BEFORE the gates below. An edge that happens while sends are
            // suppressed (replay, spectating, automatic messages off) must be consumed here, or it
            // would fire the moment the gate opens and report something long past.
            _prevFlagBits = state.FlagBits;
            _prevCurrentLap = state.CurrentLap;

            // Keep the last USABLE best. A transient 0 or sentinel would otherwise poison the
            // baseline, and because an improvement requires a usable previous best, the next
            // genuine personal best would be swallowed - the trigger would quietly stop working
            // for the rest of the session with no visible cause. A legitimate reset arrives with a
            // session change, which re-baselines through Rearm anyway.
            if (IsUsableLap(state.BestLapTime))
                _prevBestLap = state.BestLapTime;

            if (plan == null || !plan.AutoMessagesEnabled) return 0;
            if (state.IsReplay && !plan.AllowDuringReplay) return 0;
            if (state.IsSpectating && !plan.AllowWhileSpectating) return 0;
            if (flagRises == 0 && !enteringPit && !leavingPit && !bestImproved && !lapCompleted) return 0;

            var rules = plan.Rules;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (!rule.AllowsSession(state.Session)) continue;

                bool match;
                switch (rule.Kind)
                {
                    case TriggerKind.Flag:
                        match = (flagRises & (1 << (int)rule.Flag)) != 0;
                        break;
                    case TriggerKind.EnteringPit:
                        match = enteringPit;
                        break;
                    case TriggerKind.LeavingPit:
                        match = leavingPit;
                        break;
                    case TriggerKind.FastestLap:
                        match = bestImproved;
                        break;
                    case TriggerKind.LapCompleted:
                        match = lapCompleted;
                        break;
                    default:
                        match = false; // ButtonOnly never reaches here, but never fire on a value we don't know
                        break;
                }

                if (match) fired.Add(rule.ActionIndex);
            }

            return fired.Count;
        }

        private void Rearm(TriggerState state)
        {
            _armed = true;
            _sessionId = state.SessionId;
            _sessionType = state.SessionTypeName;
            _prevFlagBits = state.FlagBits;
            _prevBestLap = state.BestLapTime;
            _prevCurrentLap = state.CurrentLap;

            // Treat the current pit value as already settled, so the first real change still needs
            // a full debounce window rather than firing off a half-observed transition.
            _pitStable = Normalize(state.InPitLane);
            _pitCandidate = _pitStable;
            _pitStableCount = PitStableSamples;

            // Reset per session, or "I drove in the last session" would license a bogus pit entry
            // in the next one. A rolling start re-latches on the first moving sample anyway.
            _hasMoved = state.SpeedKmh >= MovingSpeedKmh;
        }

        /// <summary>
        /// Feeds one pit sample into the debounce. Returns true only on the tick where a NEW value
        /// finally settles — i.e. exactly once per real pit-lane transition.
        /// </summary>
        private bool AdvancePitDebounce(int pit)
        {
            if (pit == _pitCandidate)
            {
                if (_pitStableCount < PitStableSamples) _pitStableCount++;
            }
            else
            {
                _pitCandidate = pit;
                _pitStableCount = 1;
            }

            if (_pitStableCount < PitStableSamples || _pitCandidate == _pitStable)
                return false;

            _pitStable = _pitCandidate;
            return true;
        }

        /// <summary>IsInPitLane is an Int32; nothing promises the value is exactly 1.</summary>
        private static int Normalize(int inPitLane)
        {
            return inPitLane != 0 ? 1 : 0;
        }

        /// <summary>
        /// A best lap we can compare against. Zero or negative means "no lap yet"; some game readers
        /// park an absurd sentinel there instead, so anything over an hour is treated as unset too.
        /// </summary>
        private static bool IsUsableLap(TimeSpan t)
        {
            return t > TimeSpan.Zero && t < TimeSpan.FromHours(1);
        }
    }
}

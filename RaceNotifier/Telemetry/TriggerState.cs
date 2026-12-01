using System;
using RaceNotifier.Settings;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// Immutable raw telemetry the edge detector needs for ONE sample.
    ///
    /// A struct on purpose: DataUpdate builds one of these ~60 times a second on SimHub's data
    /// thread, and a class would mean roughly 3600 gen0 allocations a minute for a value that dies
    /// immediately. Deliberately free of any SimHub, GameReaderCommon or iRacingSDK type, so the
    /// whole trigger engine is testable without a sim installed — the plugin layer is responsible
    /// for translating both the normalized telemetry AND the iRacing raw data into these fields.
    /// </summary>
    public struct TriggerState
    {
        /// <summary>
        /// The "game is not running" sample. Evaluating it disarms the engine's baseline.
        /// </summary>
        public static readonly TriggerState Stopped = default(TriggerState);

        public bool GameRunning { get; }

        /// <summary>SimHub's per-session Guid. The primary "we are in a different session now" signal.</summary>
        public Guid SessionId { get; }

        private readonly string _sessionTypeName;

        /// <summary>
        /// Never null. Normalized on READ rather than in the constructor because default(TriggerState)
        /// — which is exactly what <see cref="Stopped"/> is — skips the constructor entirely.
        /// </summary>
        public string SessionTypeName { get { return _sessionTypeName ?? ""; } }

        /// <summary>Classified once per tick here rather than per rule inside the matching loop.</summary>
        public SessionKind Session { get; }

        public bool IsReplay { get; }
        public bool IsSpectating { get; }

        /// <summary>Bit (int)FlagKind set when that flag is out. See <see cref="PackFlags"/>.</summary>
        public int FlagBits { get; }

        /// <summary>Native Int32 (0/1) — not a bool, because StatusDataBase.IsInPitLane isn't one.</summary>
        public int InPitLane { get; }

        public TimeSpan BestLapTime { get; }

        /// <summary>
        /// Road speed. Used only to tell "I climbed into the car, which happens to be parked in the
        /// pit box" apart from "I drove into the pit lane" — the two are identical in IsInPitLane.
        /// </summary>
        public double SpeedKmh { get; }

        /// <summary>
        /// StatusDataBase.IsInPit — the pit BOX/stall, not the lane. Used to tell driving into the
        /// pit lane (lane first, box later) apart from a reset or tow, which lands in both at once.
        /// </summary>
        public int InPitBox { get; }

        /// <summary>
        /// StatusDataBase.CurrentLap — discrete, and monotonic within a session, so a rise is a
        /// completed lap. The lap-completed trigger is an edge on this, not on BestLapTime: the
        /// session best only moves when a lap is also the fastest, and the game may report a 0
        /// or absent last-lap time for an unclean lap without stopping the lap counter.
        /// </summary>
        public int CurrentLap { get; }

        public TriggerState(bool gameRunning, Guid sessionId, string sessionTypeName,
                            SessionKind session, bool isReplay, bool isSpectating,
                            int flagBits, int inPitLane, TimeSpan bestLapTime, double speedKmh,
                            int inPitBox, int currentLap)
        {
            SpeedKmh = speedKmh;
            InPitBox = inPitBox;
            GameRunning = gameRunning;
            SessionId = sessionId;
            _sessionTypeName = sessionTypeName;
            Session = session;
            IsReplay = isReplay;
            IsSpectating = isSpectating;
            FlagBits = flagBits;
            InPitLane = inPitLane;
            BestLapTime = bestLapTime;
            CurrentLap = currentLap;
        }

        public bool HasFlag(FlagKind kind)
        {
            return (FlagBits & (1 << (int)kind)) != 0;
        }

        /// <summary>
        /// Packs the seven normalized Flag_* ints into one bitmask — no array, no allocation. Lets
        /// the engine find every rising flag in a single "current &amp; ~previous". Any non-zero
        /// counts as set: these are Int32s and nothing promises the value is exactly 1.
        /// </summary>
        public static int PackFlags(int green, int yellow, int blue, int white,
                                    int black, int orange, int checkered)
        {
            int bits = 0;
            if (green != 0) bits |= 1 << (int)FlagKind.Green;
            if (yellow != 0) bits |= 1 << (int)FlagKind.Yellow;
            if (blue != 0) bits |= 1 << (int)FlagKind.Blue;
            if (white != 0) bits |= 1 << (int)FlagKind.White;
            if (black != 0) bits |= 1 << (int)FlagKind.Black;
            if (orange != 0) bits |= 1 << (int)FlagKind.Orange;
            if (checkered != 0) bits |= 1 << (int)FlagKind.Checkered;
            return bits;
        }

        /// <summary>
        /// Buckets SimHub's SessionTypeName. That string is game-specific free text ("RACE",
        /// "Race 1", "Lone Qualify", "Offline Testing"), so this is a deliberately loose,
        /// case-insensitive contains-test rather than an exact match. First match wins; anything
        /// unrecognised — including null/blank — is Other, never silently treated as a race.
        ///
        /// This is the ONLY place the heuristic lives, so a per-game fix has exactly one home.
        /// On iRacing it is superseded by the raw SessionState enum.
        /// </summary>
        public static SessionKind ClassifySession(string sessionTypeName)
        {
            if (string.IsNullOrWhiteSpace(sessionTypeName))
                return SessionKind.Other;

            if (Contains(sessionTypeName, "practice")) return SessionKind.Practice;
            if (Contains(sessionTypeName, "qual")) return SessionKind.Qualifying;
            if (Contains(sessionTypeName, "race")) return SessionKind.Race;
            return SessionKind.Other;
        }

        private static bool Contains(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}

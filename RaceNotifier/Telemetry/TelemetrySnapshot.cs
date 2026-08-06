using System;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// Immutable point-in-time view of the telemetry the message variables need. Swapped as a single
    /// volatile reference from the SimHub data thread and read lock-free at send time.
    ///
    /// Every field here is DISCRETE — flag name, lap number, position, completed lap time. That is
    /// deliberate: DataUpdate only allocates a new snapshot when one of them actually changes, so a
    /// continuously-varying value (CurrentLapTime, speed, fuel) must never be added without
    /// rethinking that, or the ~60 Hz path would allocate on every single tick.
    /// </summary>
    public sealed class TelemetrySnapshot
    {
        public static readonly TelemetrySnapshot Empty =
            new TelemetrySnapshot(false, "", 0, 0, TimeSpan.Zero);

        public bool GameRunning { get; }
        public string FlagName { get; }
        public int CurrentLap { get; }
        public int Position { get; }
        public TimeSpan LastLapTime { get; }

        public TelemetrySnapshot(bool gameRunning, string flagName, int currentLap, int position,
                                 TimeSpan lastLapTime)
        {
            GameRunning = gameRunning;
            FlagName = flagName ?? "";
            CurrentLap = currentLap;
            Position = position;
            LastLapTime = lastLapTime;
        }
    }
}

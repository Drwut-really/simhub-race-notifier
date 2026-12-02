using System;

namespace RaceNotifier.Telemetry
{
    /// <summary>
    /// Immutable point-in-time view of the telemetry the message variables need. Swapped as a single
    /// volatile reference from the SimHub data thread and read lock-free at send time.
    ///
    /// Every field here is DISCRETE — flag name, lap number, position, completed lap time, and fuel
    /// QUANTIZED to 0.1 L / whole percent. That is deliberate: DataUpdate only allocates a new
    /// snapshot when one of them actually changes. Raw fuel is continuous and would allocate on
    /// every single tick of the ~60 Hz path, so it may only enter here through the quantization
    /// applied in DataUpdate — a raw value must never be stored on this class.
    /// </summary>
    public sealed class TelemetrySnapshot
    {
        public static readonly TelemetrySnapshot Empty =
            new TelemetrySnapshot(false, "", 0, 0, TimeSpan.Zero, 0, 0.0, 0);

        public bool GameRunning { get; }
        public string FlagName { get; }
        public int CurrentLap { get; }
        public int Position { get; }
        public TimeSpan LastLapTime { get; }

        /// <summary>
        /// The same flag bitmask the trigger engine compares (bit = (int)FlagKind). Carried here so
        /// {flag} can name the raised flag when the game leaves Flag_Name blank — iRacing does
        /// exactly that for the meatball, even though it sets Flag_Orange.
        /// </summary>
        public int FlagBits { get; }

        /// <summary>
        /// Fuel (or energy) remaining, already rounded to 0.1 in DataUpdate — in the unit SimHub's
        /// normalized layer reports, which is liters for combustion cars. Never a raw value.
        /// </summary>
        public double Fuel { get; }

        /// <summary>
        /// Fuel remaining as a whole percent of the tank (0-100), already rounded in DataUpdate.
        /// </summary>
        public int FuelPercent { get; }

        public TelemetrySnapshot(bool gameRunning, string flagName, int currentLap, int position,
                                 TimeSpan lastLapTime, int flagBits,
                                 double fuel, int fuelPercent)
        {
            GameRunning = gameRunning;
            FlagName = flagName ?? "";
            CurrentLap = currentLap;
            Position = position;
            LastLapTime = lastLapTime;
            FlagBits = flagBits;
            Fuel = fuel;
            FuelPercent = fuelPercent;
        }
    }
}

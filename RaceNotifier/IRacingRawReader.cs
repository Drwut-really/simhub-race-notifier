using System;
using GameReaderCommon;
using RaceNotifier.Settings;

namespace RaceNotifier
{
    /// <summary>
    /// Optional iRacing-only enrichment for the trigger engine.
    ///
    /// SimHub's normalized layer exposes seven flags and an IsInPitLane Int32. iRacing's own SDK
    /// exposes a 25-state SessionFlags bitfield and a real OnPitRoad bool, and SimHub already ships
    /// iRacingSDK.dll in its install folder — so this reads them directly. No third-party plugin.
    ///
    /// Detection is by CAST, not by game name: if GetRawDataObject() hands back an
    /// iRacingSDK.DataSample we are on iRacing, whatever SimHub happens to call the game. Every
    /// other sim gets false and the caller falls back to the normalized layer unchanged.
    ///
    /// Deliberately lives OUTSIDE Telemetry\ and Settings\ — those stay free of SimHub and iRacing
    /// types so the trigger engine remains unit-testable with no sim installed. The raw values are
    /// folded into the same plain ints TriggerState already carries, so the engine cannot tell a
    /// caution bit from a yellow one.
    ///
    /// NOT thread-safe: one instance, read only from SimHub's data thread.
    /// </summary>
    internal sealed class IRacingRawReader
    {
        // iRacingSDK.Telemetry derives from Dictionary<string, object>, so its typed properties are
        // key lookups that throw when a variable is absent. Reading through the dictionary instead
        // means a missing variable is a miss, not an exception on the data thread.
        private const string SessionFlagsKey = "SessionFlags";
        private const string OnPitRoadKey = "OnPitRoad";

        // irsdk SessionFlags bit values. Hard-coded rather than referencing the enum so a rename or
        // removal in a future bundled iRacingSDK.dll cannot break the build. Verified against
        // iRacingSDK 1.0.9708.30842.
        private const uint FlagCaution = 0x00004000;
        private const uint FlagCautionWaving = 0x00008000;
        private const uint FlagTenToGo = 0x00000800;
        private const uint FlagFiveToGo = 0x00001000;
        private const uint FlagOneLapToGreen = 0x00000200;

        /// <summary>Latched after the first failure so a broken path is not retried ~60x/second.</summary>
        private bool _unavailable;

        private bool _attached;
        private bool _loggedAttach;

        /// <summary>True once raw iRacing data has actually been read. Surfaced as a dashboard property.</summary>
        public bool IsAvailable { get { return _attached; } }

        /// <summary>Call when the game stops, so switching sims without restarting SimHub re-detects.</summary>
        public void Reset()
        {
            _unavailable = false;
            _attached = false;
            _loggedAttach = false;
        }

        /// <summary>
        /// Reads the iRacing-only values. Returns false — leaving both outputs at their neutral
        /// defaults — for any other sim, or if anything at all goes wrong.
        /// </summary>
        /// <param name="extraFlagBits">Bits to OR into the normalized flag mask (FlagKind 7..10).</param>
        /// <param name="onPitRoad">1/0 from the real bool, or -1 when unavailable.</param>
        public bool TryRead(StatusDataBase data, out int extraFlagBits, out int onPitRoad)
        {
            extraFlagBits = 0;
            onPitRoad = -1;

            if (_unavailable || data == null)
                return false;

            try
            {
                var sample = data.GetRawDataObject() as iRacingSDK.DataSample;
                if (sample == null || !sample.IsConnected)
                    return false; // not iRacing (or not connected yet) - not a failure, just nothing to add

                var telemetry = sample.Telemetry;
                if (telemetry == null)
                    return false;

                object rawFlags;
                bool haveFlags = telemetry.TryGetValue(SessionFlagsKey, out rawFlags);
                if (haveFlags)
                    extraFlagBits = MapFlags(ToUInt32(rawFlags));

                object rawPit;
                if (telemetry.TryGetValue(OnPitRoadKey, out rawPit) && rawPit is bool)
                    onPitRoad = ((bool)rawPit) ? 1 : 0;

                // Only claim we attached if a value actually came back. Reporting "attached" for a
                // DataSample whose telemetry has neither key would send you hunting the wrong
                // problem when an iRacing-only flag trigger never fires.
                if (!haveFlags && onPitRoad < 0)
                    return false;

                _attached = true;
                if (!_loggedAttach)
                {
                    _loggedAttach = true;
                    SimHub.Logging.Current.Info(
                        "[RaceNotifier] iRacing raw telemetry attached (SessionFlags=" + haveFlags
                        + ", OnPitRoad=" + (onPitRoad >= 0)
                        + "). Caution and countdown flag triggers are available.");
                }
                return true;
            }
            catch (Exception ex)
            {
                // Includes the FileNotFoundException a future SimHub would cause by dropping
                // iRacingSDK.dll. Degrade to normalized-only rather than break the plugin.
                _unavailable = true;
                extraFlagBits = 0;
                onPitRoad = -1;
                SimHub.Logging.Current.Info(
                    "[RaceNotifier] iRacing raw telemetry unavailable, using normalized data only: "
                    + ex.Message);
                return false;
            }
        }

        /// <summary>Translates irsdk bits into the FlagKind bit positions the engine compares.</summary>
        private static int MapFlags(uint sessionFlags)
        {
            int bits = 0;
            // iRacing raises 'caution' for a full-course yellow and 'cautionWaving' as it comes out;
            // both mean the same thing to a driver, so they collapse into one trigger.
            if ((sessionFlags & (FlagCaution | FlagCautionWaving)) != 0)
                bits |= 1 << (int)FlagKind.Caution;
            if ((sessionFlags & FlagTenToGo) != 0)
                bits |= 1 << (int)FlagKind.TenToGo;
            if ((sessionFlags & FlagFiveToGo) != 0)
                bits |= 1 << (int)FlagKind.FiveToGo;
            if ((sessionFlags & FlagOneLapToGreen) != 0)
                bits |= 1 << (int)FlagKind.OneLapToGreen;
            return bits;
        }

        /// <summary>
        /// The bitfield arrives boxed as an int, uint or the SessionFlags enum depending on how the
        /// SDK read it. Convert.ToUInt32 throws on a negative int, so go via Int64 and wrap.
        /// </summary>
        private static uint ToUInt32(object value)
        {
            if (value == null) return 0;
            if (value is uint) return (uint)value;
            if (value is int) return unchecked((uint)(int)value);
            return unchecked((uint)Convert.ToInt64(value));
        }
    }
}

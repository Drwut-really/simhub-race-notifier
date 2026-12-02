using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using GameReaderCommon;
using RaceNotifier.Notifications;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;
using RaceNotifier.UI;
using SimHub.Plugins;

namespace RaceNotifier
{
    [PluginDescription("Send preset messages to Discord or a custom webhook — on a bound wheel button, or automatically on flags, pit entry/exit and personal bests.")]
    [PluginAuthor("John Ebersole")]
    [PluginName("Race Notifier")]
    public class RaceNotifierPlugin : IPlugin, IDataPlugin, IWPFSettingsV2
    {
        public RaceNotifierSettings Settings;
        public NotificationDispatcher Dispatcher;

        // Latest telemetry for message-variable substitution. Written on the SimHub data thread,
        // read lock-free at send time; the value is an immutable snapshot swapped by reference.
        private volatile TelemetrySnapshot _telemetry = TelemetrySnapshot.Empty;

        // Automatic-send rules. Built on the WPF thread whenever settings change and swapped in as
        // one reference, so the data thread never enumerates a List the settings UI is mutating.
        private volatile TriggerPlan _triggerPlan = TriggerPlan.Empty;

        // Reused across ticks — the ~60 Hz path must not allocate when nothing has changed.
        private readonly TriggerEngine _triggers = new TriggerEngine();
        private readonly IRacingRawReader _raw = new IRacingRawReader();
        private readonly List<int> _firedBuffer = new List<int>(4);

        // Diagnostics surfaced as dashboard properties. Written on the data thread, read on
        // SimHub's property threads; strings and are only ever replaced wholesale.
        private volatile string _lastTriggerMatched = "none";
        private volatile string _lastSessionKind = "unknown";

        // Data-thread only: the last classified session, so the string above is rebuilt on change
        // rather than every tick.
        private SessionKind _sessionKind = (SessionKind)(-1);

        /// <summary>Latest telemetry snapshot used to resolve message variables like {flag}.</summary>
        public TelemetrySnapshot CurrentTelemetry => _telemetry;

        public PluginManager PluginManager { get; set; }

        public ImageSource PictureIcon => UI.PluginIcon.Default;

        public string LeftMenuTitle => "Race Notifier";

        /// <summary>
        /// SimHub prefixes every plugin action with the plugin's CLASS name, so the real bindable
        /// action names are "&lt;ActionPrefix&gt;.SendMessageN" (e.g. "RaceNotifierPlugin.SendMessage1").
        /// The settings UI must bind to exactly this, or the button press hits a non-existent action.
        /// </summary>
        public string ActionPrefix => GetType().Name;

        /// <summary>Plugin version, read from the assembly so it can never drift from AssemblyInfo.</summary>
        public static string Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public void Init(PluginManager pluginManager)
        {
            SimHub.Logging.Current.Info("[RaceNotifier] Starting plugin " + Version);

            Settings = this.ReadCommonSettings<RaceNotifierSettings>("GeneralSettings", () => new RaceNotifierSettings());
            Settings.EnsureInitialized();
            RebuildTriggerPlan();

            Dispatcher = new NotificationDispatcher(() => Settings, () => CurrentTelemetry);
            Dispatcher.OnSent = msg => this.TriggerEvent("MessageSent");
            Dispatcher.OnFailed = msg => this.TriggerEvent("MessageFailed");

            // Events you can bind to SimHub sounds / LEDs.
            this.AddEvent("MessageSent");
            this.AddEvent("MessageFailed");

            // Properties you can show on a dashboard.
            this.AttachDelegate("LastSendStatus", () => Dispatcher.LastStatus);
            this.AttachDelegate("LastSendMessage", () => Dispatcher.LastMessage);

            // Trigger diagnostics. On a sim rig there is no debugger, so these plus the log lines
            // are the whole story for "why did/didn't my automatic message send?".
            this.AttachDelegate("TriggerArmed", () => _triggers.IsArmed);
            this.AttachDelegate("LastTriggerMatched", () => _lastTriggerMatched);
            this.AttachDelegate("SessionKind", () => _lastSessionKind);
            this.AttachDelegate("IRacingRawActive", () => _raw.IsAvailable);

            // Fixed pool of bindable actions "RaceNotifierPlugin.SendMessage1..MaxMessages".
            // Registering the same set on every launch is what removes the old grow-the-pool dance:
            // a newly added message is bindable immediately, with no SimHub restart, ever.
            for (int i = 1; i <= RaceNotifierSettings.MaxMessages; i++)
                RegisterAction(i);

            SimHub.Logging.Current.Info("[RaceNotifier] Registered " + RaceNotifierSettings.MaxMessages
                + " bindable actions as '" + ActionPrefix + ".SendMessage1.."
                + RaceNotifierSettings.MaxMessages + "'. " + Settings.Presets.Count
                + " message(s) configured, PluginEnabled=" + Settings.PluginEnabled
                + ", AutoMessagesEnabled=" + Settings.AutoMessagesEnabled
                + ", " + _triggerPlan.Rules.Count + " automatic trigger(s) armed."
                + " Bind a wheel button under Controls & Events; SimHub press types (Short/Long/Short-and-long) apply.");
        }

        /// <summary>
        /// Registers the bindable SimHub ACTION for one slot index. Fires the message on
        /// actionStart — the press-type-aware callback — so SimHub's native press types
        /// (Short / Long / Short-and-long, chosen per binding in Controls &amp; Events) are honored.
        /// actionEnd (release) is an intentional no-op.
        /// </summary>
        private void RegisterAction(int idx)
        {
            int captured = idx; // capture for the closure
            // SimHub ACTION (not an input mapping): actions are processed by SimHub's press-type
            // system, so a binding set to "Long press" fires only after the hold threshold, etc.
            // Fire on actionStart so the configured press type is honored; release is a no-op.
            // (Do NOT use the AddAction pressFallback overload — it fires on every plain press
            // regardless of the configured press type, which would defeat press-type filtering.)
            this.AddAction(
                actionName: "SendMessage" + captured,
                actionStart: (a, b) => Dispatcher.FireByActionIndex(captured, "press"),
                actionEnd: (a, b) => { });
        }

        /// <summary>
        /// Rebuilds the immutable trigger plan from the current settings. Call on the UI thread after
        /// ANY settings edit — PersistSettings() does, and the settings panel calls that after every
        /// change, so this stays in step for free.
        /// </summary>
        public void RebuildTriggerPlan()
        {
            _triggerPlan = TriggerPlan.Build(Settings);
        }

        public void End(PluginManager pluginManager)
        {
            this.SaveCommonSettings("GeneralSettings", Settings);
            Dispatcher?.Dispose();
        }

        /// <summary>Persist settings immediately (called by the settings UI after edits).</summary>
        public void PersistSettings()
        {
            RebuildTriggerPlan();
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            var d = data.NewData;
            bool running = data.GameRunning && d != null;

            // --- 1. Read the flags once. They feed BOTH the {flag} variable and the trigger edges,
            //        so the two can never disagree about what is out on track.
            int flagBits = 0;
            int pitLane = 0;
            if (running)
            {
                flagBits = TriggerState.PackFlags(
                    d.Flag_Green, d.Flag_Yellow, d.Flag_Blue, d.Flag_White,
                    d.Flag_Black, d.Flag_Orange, d.Flag_Checkered);
                pitLane = d.IsInPitLane;

                // iRacing only: adds the caution/countdown bits the normalized layer has no
                // equivalent for, and replaces IsInPitLane with the real OnPitRoad bool.
                // Session type is NOT taken from raw data: iRacing reports SessionState.Racing in a
                // practice session too, so it cannot tell a race from practice.
                int extraFlags, rawPitRoad;
                if (_raw.TryRead(d, out extraFlags, out rawPitRoad))
                {
                    flagBits |= extraFlags;
                    if (rawPitRoad >= 0) pitLane = rawPitRoad;
                }
            }

            // --- 2. Variable snapshot. Every field is discrete (flags / lap / position / last lap /
            //        quantized fuel), so this still allocates only when a value actually changed.
            string flag = running ? (d.Flag_Name ?? "") : "";
            int lap = running ? d.CurrentLap : 0;
            int position = running ? d.Position : 0;
            TimeSpan lastLap = running ? d.LastLapTime : TimeSpan.Zero;

            // Fuel is the one continuous source on the snapshot, so it is QUANTIZED before it gets
            // anywhere near the change detector: 0.1 L and whole-percent steps. A car burns a few
            // liters per lap, so the quantized values change a few times a second at worst — the
            // ~60 Hz path still allocates only on a real change, never per tick. Do not store a
            // raw fuel value on TelemetrySnapshot; see its doc comment and telemetry-coverage.md.
            double fuel = running ? Math.Round(d.Fuel, 1) : 0.0;
            int fuelPercent = running ? (int)Math.Round(d.FuelPercent) : 0;

            var current = _telemetry;
            if (current.GameRunning != running
                || current.CurrentLap != lap
                || current.Position != position
                || current.LastLapTime != lastLap
                || current.FlagBits != flagBits
                || !string.Equals(current.FlagName, flag, StringComparison.Ordinal)
                || current.Fuel != fuel
                || current.FuelPercent != fuelPercent)
            {
                _telemetry = new TelemetrySnapshot(running, flag, lap, position, lastLap, flagBits, fuel, fuelPercent);
            }

            // --- 3. Trigger edges. TriggerState is a struct, so this allocates nothing per tick.
            TriggerState state;
            if (running)
            {
                var sessionKind = TriggerState.ClassifySession(d.SessionTypeName);
                // enum.ToString() allocates a fresh string EVERY call, so doing it unconditionally
                // here would allocate ~60 strings a second on the data thread for a value that
                // changes a handful of times per session.
                if (sessionKind != _sessionKind)
                {
                    _sessionKind = sessionKind;
                    _lastSessionKind = sessionKind.ToString();
                }

                state = new TriggerState(true, data.SessionId, d.SessionTypeName, sessionKind,
                                         d.IsGameReplay, d.Spectating, flagBits, pitLane,
                                         d.BestLapTime, d.SpeedKmh, d.IsInPit, d.CurrentLap);
            }
            else
            {
                _raw.Reset(); // re-detect if the user switches sims without restarting SimHub
                state = TriggerState.Stopped;
            }

            // Always evaluate, even with an empty plan: it keeps the baseline current, so enabling a
            // trigger mid-session cannot fire off an edge that happened before you enabled it.
            // Nothing here may throw — this is SimHub's data thread.
            try
            {
                int fired = _triggers.Evaluate(state, _triggerPlan, _firedBuffer);
                for (int i = 0; i < fired; i++)
                {
                    int idx = _firedBuffer[i];
                    // This records that the trigger MATCHED. The dispatcher may still drop it (on
                    // cooldown, no destination, master switch off) — pair this with LastSendStatus
                    // and the log to tell "never triggered" apart from "triggered but not sent".
                    _lastTriggerMatched = DescribeTrigger(idx) + " -> msg " + idx;
                    Dispatcher.FireByActionIndex(idx, "trigger", automatic: true);
                }
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Info("[RaceNotifier] Trigger evaluation failed: " + ex);
            }
        }

        /// <summary>Human-readable cause for the LastTriggerFired dashboard property.</summary>
        private string DescribeTrigger(int actionIndex)
        {
            var rules = _triggerPlan.Rules;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].ActionIndex != actionIndex) continue;
                return rules[i].Kind == TriggerKind.Flag
                    ? rules[i].Flag.ToString()
                    : rules[i].Kind.ToString();
            }
            return "trigger";
        }

        public Control GetWPFSettingsControl(PluginManager pluginManager)
        {
            return new SettingsControl(this);
        }
    }
}

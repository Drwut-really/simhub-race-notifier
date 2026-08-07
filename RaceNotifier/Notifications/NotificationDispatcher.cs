using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;

namespace RaceNotifier.Notifications
{
    /// <summary>
    /// Owns the HttpClient and a single background worker. Button callbacks enqueue work
    /// here so sending never blocks SimHub's UI/data threads. Applies per-preset cooldown,
    /// retries once on failure, then reports status + fires events.
    /// </summary>
    public class NotificationDispatcher : IDisposable
    {
        private readonly Func<RaceNotifierSettings> _getSettings;
        private readonly Func<TelemetrySnapshot> _getTelemetry;
        private readonly Dictionary<DestinationType, INotifier> _notifiers;
        private readonly HttpClient _http;
        private readonly BlockingCollection<Job> _queue = new BlockingCollection<Job>(new ConcurrentQueue<Job>());
        private readonly Thread _worker;
        private readonly Dictionary<int, DateTime> _lastFireUtc = new Dictionary<int, DateTime>();
        private readonly object _cooldownLock = new object();

        /// <summary>Invoked (on the worker thread) with the message text after a successful send.</summary>
        public Action<string> OnSent;

        /// <summary>Invoked (on the worker thread) with the message text after a failed send.</summary>
        public Action<string> OnFailed;

        public string LastStatus { get; private set; } = "";
        public string LastMessage { get; private set; } = "";

        private class Job
        {
            public string Message;
            public List<Destination> Destinations;
        }

        public NotificationDispatcher(Func<RaceNotifierSettings> getSettings, Func<TelemetrySnapshot> getTelemetry)
        {
            _getSettings = getSettings;
            _getTelemetry = getTelemetry;
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            _notifiers = new Dictionary<DestinationType, INotifier>
            {
                { DestinationType.Discord, new DiscordNotifier(_http) },
                { DestinationType.CustomWebhook, new CustomWebhookNotifier(_http) }
            };
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "RaceNotifierSender"
            };
            _worker.Start();
        }

        /// <summary>
        /// Smallest gap allowed between AUTOMATIC sends of the same message. Button presses are
        /// deliberately exempt — you asked for those explicitly, so they honor only your own cooldown.
        /// </summary>
        public const double TriggerCooldownFloorSeconds = 5.0;

        /// <summary>
        /// Called from the SimHub action callback, and from DataUpdate for an automatic trigger.
        /// <paramref name="idx"/> is the preset's ActionIndex. <paramref name="phase"/> is "press"
        /// for a bound button and "trigger" for an automatic send; it is included for logging.
        /// </summary>
        /// <param name="automatic">
        /// True for a telemetry-driven send. Raises the cooldown to at least
        /// <see cref="TriggerCooldownFloorSeconds"/>, and skips EnsureInitialized — that method is a
        /// WRITER (RemoveAll, index reassignment) and an automatic fire arrives on SimHub's data
        /// thread, which must never mutate the settings lists while the UI may be reading them.
        /// </param>
        public void FireByActionIndex(int idx, string phase = "press", bool automatic = false)
        {
            var settings = _getSettings();
            if (settings == null)
            {
                SimHub.Logging.Current.Info("[RaceNotifier] SendMessage" + idx + " fired, but settings are null — ignored.");
                return;
            }
            if (!automatic)
                settings.EnsureInitialized();

            // One line per press/release so the whole path is visible in SimHub.txt.
            SimHub.Logging.Current.Info("[RaceNotifier] SendMessage" + idx + " fired (" + phase + ").");

            // Master switch: when off, drop everything (the plugin stays loaded).
            if (!settings.PluginEnabled)
            {
                SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: plugin is OFF (master switch).");
                return;
            }

            var preset = settings.Presets.FirstOrDefault(p => p != null && p.ActionIndex == idx);
            if (preset == null)
            {
                SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: no message has ActionIndex " + idx + ".");
                return;
            }
            if (!preset.Enabled)
            {
                SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: message " + idx + " (\"" + preset.Name + "\") is NOT enabled. Turn on its Enabled toggle.");
                return;
            }
            if (string.IsNullOrWhiteSpace(preset.Text))
            {
                SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: message " + idx + " has no text.");
                return;
            }

            // Per-preset cooldown, keyed by the stable ActionIndex. Automatic sends get a hard floor
            // so a flapping telemetry value cannot spam a team channel. The key is shared with button
            // presses on purpose: one message, one cooldown clock.
            double cooldown = automatic
                ? Math.Max(preset.CooldownSeconds, TriggerCooldownFloorSeconds)
                : preset.CooldownSeconds;

            lock (_cooldownLock)
            {
                if (_lastFireUtc.TryGetValue(idx, out var last) &&
                    (DateTime.UtcNow - last).TotalSeconds < cooldown)
                {
                    SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: message " + idx
                        + " is on cooldown (" + cooldown + "s"
                        + (automatic && cooldown > preset.CooldownSeconds ? ", automatic floor" : "") + ").");
                    return;
                }
                _lastFireUtc[idx] = DateTime.UtcNow;
            }

            // Null-tolerant: an automatic fire skips EnsureInitialized (it is a writer and this may
            // be the data thread), so this cannot assume the list has been normalized.
            var wanted = preset.TargetDestinationIds;
            var targets = wanted == null
                ? new List<Destination>()
                : settings.Destinations.Where(d => wanted.Contains(d.Id)).ToList();
            if (targets.Count == 0)
            {
                SimHub.Logging.Current.Info("[RaceNotifier]   -> ignored: message " + idx + " has no destination selected (tick a box under \"Send to\").");
                return;
            }

            SimHub.Logging.Current.Info("[RaceNotifier]   -> enqueued message " + idx + " to " + targets.Count + " destination(s).");
            var rendered = MessageVariables.Render(preset.Text, Telemetry());
            _queue.Add(new Job { Message = ApplyPrefix(settings, rendered), Destinations = targets });
        }

        /// <summary>
        /// Fire-and-forget a one-off test message to a single destination.
        /// Honors the master switch: when the plugin is disabled, tests are muted too.
        /// </summary>
        public void SendTest(Destination destination, string message)
        {
            if (destination == null)
                return;

            var settings = _getSettings();
            if (settings != null && !settings.PluginEnabled)
                return;

            _queue.Add(new Job
            {
                Message = ApplyPrefix(settings, MessageVariables.Render(message, Telemetry())),
                Destinations = new List<Destination> { destination }
            });
        }

        /// <summary>Latest telemetry snapshot, never null even if the accessor is missing or throws.</summary>
        private TelemetrySnapshot Telemetry()
        {
            try { return _getTelemetry?.Invoke() ?? TelemetrySnapshot.Empty; }
            catch { return TelemetrySnapshot.Empty; }
        }

        private static string ApplyPrefix(RaceNotifierSettings settings, string text)
        {
            if (settings != null && settings.PrefixSenderName && !string.IsNullOrWhiteSpace(settings.SenderName))
                return "[" + settings.SenderName + "] " + text;
            return text;
        }

        private void WorkerLoop()
        {
            foreach (var job in _queue.GetConsumingEnumerable())
            {
                try
                {
                    ProcessJob(job);
                }
                catch (Exception ex)
                {
                    SimHub.Logging.Current.Info("[RaceNotifier] Unexpected send error: " + ex);
                }
            }
        }

        private void ProcessJob(Job job)
        {
            bool allOk = true;
            foreach (var dest in job.Destinations)
            {
                if (!_notifiers.TryGetValue(dest.Type, out var notifier))
                {
                    allOk = false;
                    continue;
                }
                allOk &= TrySendWithRetry(notifier, dest, job.Message);
            }

            LastMessage = job.Message;
            if (allOk)
            {
                LastStatus = "OK";
                SimHub.Logging.Current.Info("[RaceNotifier]   -> sent OK to " + job.Destinations.Count + " destination(s).");
                OnSent?.Invoke(job.Message);
            }
            else
            {
                LastStatus = "Failed";
                SimHub.Logging.Current.Info("[RaceNotifier]   -> send FAILED (see preceding error). Status set to Failed.");
                OnFailed?.Invoke(job.Message);
            }
        }

        private bool TrySendWithRetry(INotifier notifier, Destination dest, string message)
        {
            var outcome = TrySendOnce(notifier, dest, message);
            if (outcome == SendOutcome.Success)
                return true;
            if (outcome == SendOutcome.PermanentFailure)
                return false; // deterministic client/config error — a second identical request can't help
            Thread.Sleep(1000); // one quick retry, transient failures only
            return TrySendOnce(notifier, dest, message) == SendOutcome.Success;
        }

        private SendOutcome TrySendOnce(INotifier notifier, Destination dest, string message)
        {
            try
            {
                return notifier.SendAsync(dest, message).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                // Network/transport error — transient by nature, so allow the one retry.
                SimHub.Logging.Current.Info("[RaceNotifier] Send failed to '" + dest.Name + "': " + ex.Message);
                return SendOutcome.TransientFailure;
            }
        }

        public void Dispose()
        {
            try { _queue.CompleteAdding(); } catch { }
            try { _worker.Join(2000); } catch { }
            try { _http.Dispose(); } catch { }
        }
    }
}

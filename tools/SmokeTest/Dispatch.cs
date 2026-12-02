using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using RaceNotifier.Notifications;
using RaceNotifier.Settings;
using RaceNotifier.Telemetry;

/// <summary>
/// End-to-end check of the real NotificationDispatcher against a local socket standing in for a
/// webhook. This is the path unit tests cannot reach - it does real HTTP on a real background
/// thread - and it is what proves the automatic:true parameter did not break button sends.
///
/// A raw TcpListener rather than HttpListener: HttpListener needs a urlacl or admin rights.
/// </summary>
internal static class Dispatch
{
    private const int Port = 18971;

    public static int Run()
    {
        int failures = 0;
        var received = new List<string>();
        var stop = new ManualResetEventSlim(false);

        var listener = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();
        var pump = new Thread(() => Pump(listener, received, stop)) { IsBackground = true };
        pump.Start();

        try
        {
            var settings = BuildSettings();
            var telemetry = new TelemetrySnapshot(true, "Yellow", 12, 4, TimeSpan.Parse("0:01:32.456"), 0, 12.3, 47);

            using (var dispatcher = new NotificationDispatcher(() => settings, () => telemetry))
            {
                // 1. A button press still sends, and still renders variables + sender prefix.
                dispatcher.FireByActionIndex(1, "press");
                failures += Expect("button press sends", received, 1);
                failures += ExpectBody("variables and prefix render",
                    received, "[John] Yellow lap 12 P4 1:32.456");

                // 2. Two button presses back to back both send. The 5s automatic floor must NOT
                //    apply to a deliberate press - the user asked for it.
                received.Clear();
                dispatcher.FireByActionIndex(1, "press");
                dispatcher.FireByActionIndex(1, "press");
                failures += Expect("button presses ignore the automatic floor", received, 2);

                // 3. An automatic send works...
                received.Clear();
                dispatcher.FireByActionIndex(2, "trigger", automatic: true);
                failures += Expect("automatic trigger sends", received, 1);

                // 4. ...but a second one inside the floor is suppressed, even though this preset's
                //    own cooldown is 0.
                received.Clear();
                dispatcher.FireByActionIndex(2, "trigger", automatic: true);
                failures += Expect("automatic re-fire is blocked by the 5s floor", received, 0);

                // 5. The master switch still mutes automatic sends.
                received.Clear();
                settings.PluginEnabled = false;
                dispatcher.FireByActionIndex(3, "trigger", automatic: true);
                failures += Expect("master switch mutes automatic sends", received, 0);
                settings.PluginEnabled = true;
            }
        }
        finally
        {
            stop.Set();
            try { listener.Stop(); } catch { }
        }

        return failures;
    }

    private static RaceNotifierSettings BuildSettings()
    {
        var s = new RaceNotifierSettings
        {
            PluginEnabled = true,
            AutoMessagesEnabled = true,
            SenderName = "John",
            PrefixSenderName = true
        };
        var dest = new Destination
        {
            Name = "Local",
            Type = DestinationType.CustomWebhook,
            WebhookUrl = "http://127.0.0.1:" + Port + "/hook",
            WebhookBodyFormat = WebhookBodyFormat.PlainText
        };
        s.Destinations.Add(dest);

        for (int i = 1; i <= 3; i++)
        {
            var p = new Preset
            {
                ActionIndex = i,
                Enabled = true,
                Text = "{flag} lap {lap} P{position} {laptime}",
                CooldownSeconds = 0 // isolate the automatic floor from the per-preset cooldown
            };
            p.TargetDestinationIds.Add(dest.Id);
            s.Presets.Add(p);
        }
        return s;
    }

    private static void Pump(TcpListener listener, List<string> received, ManualResetEventSlim stop)
    {
        while (!stop.IsSet)
        {
            try
            {
                using (var client = listener.AcceptTcpClient())
                using (var stream = client.GetStream())
                {
                    // HttpClient may put headers and body in separate packets, so keep reading
                    // until Content-Length bytes of body have actually arrived.
                    var buffer = new byte[8192];
                    var sb = new StringBuilder();
                    int split = -1;
                    int contentLength = 0;

                    while (true)
                    {
                        int read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0) break;
                        sb.Append(Encoding.UTF8.GetString(buffer, 0, read));
                        string sofar = sb.ToString();

                        if (split < 0)
                        {
                            split = sofar.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (split >= 0) contentLength = ParseContentLength(sofar.Substring(0, split));
                        }
                        if (split >= 0 && sofar.Length - (split + 4) >= contentLength) break;
                    }

                    string request = sb.ToString();
                    lock (received)
                        received.Add(split >= 0 ? request.Substring(split + 4) : "");

                    var response = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    stream.Write(response, 0, response.Length);
                    stream.Flush();
                }
            }
            catch { if (stop.IsSet) return; }
        }
    }

    private static int ParseContentLength(string headers)
    {
        foreach (var line in headers.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) continue;
            int value;
            if (int.TryParse(line.Substring("Content-Length:".Length).Trim(), out value)) return value;
        }
        return 0;
    }

    /// <summary>Sends happen on a background thread, so settle before asserting.</summary>
    private static int Expect(string label, List<string> received, int expected)
    {
        for (int i = 0; i < 40; i++)
        {
            lock (received) if (received.Count >= expected && expected > 0) break;
            Thread.Sleep(50);
        }
        Thread.Sleep(400); // give any UNWANTED extra send a chance to show up too

        int actual;
        lock (received) actual = received.Count;
        if (actual == expected) { Console.WriteLine("  OK   " + label); return 0; }
        Console.WriteLine("  FAIL " + label + " (expected " + expected + " request(s), got " + actual + ")");
        return 1;
    }

    private static int ExpectBody(string label, List<string> received, string expected)
    {
        string actual;
        lock (received) actual = received.Count > 0 ? received[0] : "(nothing)";
        if (actual == expected) { Console.WriteLine("  OK   " + label); return 0; }
        Console.WriteLine("  FAIL " + label);
        Console.WriteLine("       expected: " + expected);
        Console.WriteLine("       actual:   " + actual);
        return 1;
    }
}

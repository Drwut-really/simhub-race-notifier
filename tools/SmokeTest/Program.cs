using System;
using System.IO;
using System.Reflection;
using System.Windows;
using RaceNotifier;
using RaceNotifier.Settings;
using RaceNotifier.UI;

// Smoke test: build the Race Notifier settings panel OUTSIDE SimHub, on an STA thread, with a
// settings object that exercises every new control path (each trigger kind, an iRacing-only flag,
// the no-sessions-ticked warning, the 10-message cap). SimHub only constructs the panel when the
// user clicks the plugin in its left menu, so without this the imperative UI code is untested.
internal static class Program
{
    private const string SimHubDir = @"C:\Program Files (x86)\SimHub";

    [STAThread]
    private static int Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var name = new AssemblyName(e.Name).Name;
            var path = Path.Combine(SimHubDir, name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };

        // A WPF Application must exist before pack:// resource URIs (the compiled XAML) resolve.
        var app = new Application();

        int failures = 0;
        failures += Run("empty settings", BuildEmpty);
        failures += Run("one of each trigger + iRacing flag + no-sessions warning", BuildFull);
        failures += Run("at the 10-message cap", BuildAtCap);
        failures += Run("corrupt persisted enums and null nested lists", BuildCorrupt);

        Console.WriteLine();
        Console.WriteLine("Dispatcher (real HTTP, real background thread):");
        failures += Dispatch.Run();

        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : failures + " CHECK(S) FAILED");
        return failures;
    }

    private static int Run(string label, Func<RaceNotifierSettings> makeSettings)
    {
        try
        {
            var plugin = new RaceNotifierPlugin { Settings = makeSettings() };
            plugin.Settings.EnsureInitialized();
            plugin.RebuildTriggerPlan();

            var control = new SettingsControl(plugin);

            // Force a full layout pass so anything deferred until measure/arrange also runs.
            control.Measure(new Size(900, 4000));
            control.Arrange(new Rect(0, 0, 900, 4000));
            control.UpdateLayout();

            Console.WriteLine("  OK   " + label);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("  FAIL " + label);
            Console.WriteLine("       " + ex);
            return 1;
        }
    }

    private static RaceNotifierSettings BuildEmpty()
    {
        return new RaceNotifierSettings();
    }

    private static RaceNotifierSettings BuildFull()
    {
        var s = new RaceNotifierSettings { SenderName = "John", AutoMessagesEnabled = true };
        s.Destinations.Add(new Destination { Name = "Team Discord", Type = DestinationType.Discord, DiscordWebhookUrl = "https://example.invalid/hook" });
        s.Destinations.Add(new Destination { Name = "Raw endpoint", Type = DestinationType.CustomWebhook, WebhookUrl = "https://example.invalid/raw", WebhookBodyFormat = WebhookBodyFormat.PlainText });
        string discordId = s.Destinations[0].Id;

        s.Presets.Add(Preset(1, "Button only", TriggerKind.ButtonOnly, FlagKind.Yellow, discordId));
        s.Presets.Add(Preset(2, "Yellow flag", TriggerKind.Flag, FlagKind.Yellow, discordId));
        s.Presets.Add(Preset(3, "Caution (iRacing only)", TriggerKind.Flag, FlagKind.Caution, discordId));
        s.Presets.Add(Preset(4, "One lap to green (iRacing only)", TriggerKind.Flag, FlagKind.OneLapToGreen, discordId));
        s.Presets.Add(Preset(5, "Boxing", TriggerKind.EnteringPit, FlagKind.Yellow, discordId));
        s.Presets.Add(Preset(6, "Out lap", TriggerKind.LeavingPit, FlagKind.Yellow, discordId));
        s.Presets.Add(Preset(7, "Personal best", TriggerKind.FastestLap, FlagKind.Yellow, discordId));

        // No sessions ticked at all - must render the "can never send automatically" warning.
        var parked = Preset(8, "Parked trigger", TriggerKind.FastestLap, FlagKind.Yellow, discordId);
        parked.FireInPractice = parked.FireInQualifying = parked.FireInRace = parked.FireInOther = false;
        s.Presets.Add(parked);

        // Invalid on purpose: no text, no destination - must render the validation warning.
        s.Presets.Add(new Preset { ActionIndex = 9, Name = "Broken", Enabled = true, Trigger = TriggerKind.Flag });

        return s;
    }

    private static RaceNotifierSettings BuildAtCap()
    {
        var s = new RaceNotifierSettings();
        s.Destinations.Add(new Destination { Name = "D", Type = DestinationType.Discord, DiscordWebhookUrl = "https://example.invalid/hook" });
        for (int i = 1; i <= RaceNotifierSettings.MaxMessages; i++)
            s.Presets.Add(Preset(i, "Message " + i, TriggerKind.EnteringPit, FlagKind.Yellow, s.Destinations[0].Id));
        return s;
    }

    /// <summary>
    /// What a hand-edited or partially-written settings JSON produces. C# does not range-check
    /// enums on deserialization, and a "TargetDestinationIds": null in the file leaves the list
    /// null because the property initializer only runs at construction. The panel must open
    /// anyway - a settings screen that throws is a settings screen you cannot use to fix the file.
    /// </summary>
    private static RaceNotifierSettings BuildCorrupt()
    {
        var s = new RaceNotifierSettings();
        s.Destinations.Add(new Destination { Name = "D", Type = DestinationType.Discord, DiscordWebhookUrl = "https://example.invalid/hook" });

        var badFlag = new Preset { ActionIndex = 1, Name = "Bad flag", Enabled = true, Text = "x", Trigger = TriggerKind.Flag };
        badFlag.TriggerFlag = (FlagKind)32;
        s.Presets.Add(badFlag);

        var badKind = new Preset { ActionIndex = 2, Name = "Bad kind", Enabled = true, Text = "x" };
        badKind.Trigger = (TriggerKind)99;
        s.Presets.Add(badKind);

        var nullTargets = new Preset { ActionIndex = 3, Name = "Null targets", Enabled = true, Text = "x", Trigger = TriggerKind.EnteringPit };
        nullTargets.TargetDestinationIds = null;
        s.Presets.Add(nullTargets);

        return s;
    }

    private static Preset Preset(int idx, string name, TriggerKind kind, FlagKind flag, string destId)
    {
        var p = new Preset
        {
            ActionIndex = idx,
            Name = name,
            Enabled = true,
            Text = "Test {flag} {lap} {position} {laptime}",
            Trigger = kind,
            TriggerFlag = flag
        };
        p.TargetDestinationIds.Add(destId);
        return p;
    }
}

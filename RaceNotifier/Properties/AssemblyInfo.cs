using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;

[assembly: AssemblyTitle("RaceNotifier")]
[assembly: AssemblyDescription("SimHub plugin: send preset Discord/custom-webhook messages from a bound wheel button.")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("Race Notifier")]
[assembly: AssemblyCopyright("")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

[assembly: ComVisible(false)]
[assembly: Guid("7f3a9c21-5d84-4e6b-9a12-2c7e8b4d1f90")]

// WPF theme info for a control library.
[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,
    ResourceDictionaryLocation.SourceAssembly)]

// SINGLE SOURCE OF TRUTH for the plugin version. RaceNotifierPlugin.Version reads it by
// reflection and logs it at startup, so the startup log can never drift from the assembly again
// (before v0.2.0 the log said v0.1.5a while this file still said 1.0.0.0).
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]

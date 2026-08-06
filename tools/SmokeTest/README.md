# SmokeTest

Covers the two things `RaceNotifier.Tests` deliberately cannot reach.

`RaceNotifier.Tests` links only `Telemetry\` and `Settings\` — the pure layer, which needs no
SimHub install. That keeps the real logic testable anywhere, but it leaves two gaps:

1. **The settings panel.** ~900 lines of imperative WPF that SimHub only constructs when you click
   the plugin in its left menu. A crash there is invisible until someone opens the panel.
2. **The send path.** Real `HttpClient`, real background worker thread, real cooldown clock.

This console app builds the panel on an STA thread outside SimHub, and drives the real
`NotificationDispatcher` against a loopback socket standing in for a webhook.

It is **not part of `RaceNotifier.sln`** — it needs the SimHub assemblies and a Release build of the
plugin, so keeping it out means it can never break a normal build or `dotnet test`.

## Running it

Build the plugin in Release first, then:

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  tools\SmokeTest\SmokeTest.csproj -p:Configuration=Debug
tools\SmokeTest\bin\SmokeTest.exe
```

Exit code is the number of failed checks, so it drops straight into a script. Expected output:

```text
  OK   empty settings
  OK   one of each trigger + iRacing flag + no-sessions warning
  OK   at the 10-message cap

Dispatcher (real HTTP, real background thread):
  OK   button press sends
  OK   variables and prefix render
  OK   button presses ignore the automatic floor
  OK   automatic trigger sends
  OK   automatic re-fire is blocked by the 5s floor
  OK   master switch mutes automatic sends

ALL CHECKS PASSED
```

A `log4net:ERROR Failed to find configuration section` line is expected and harmless — SimHub's
logger has no `.config` outside SimHub itself.

## What it does not cover

Anything that needs live telemetry: the edge detection is unit tested, but whether the values
arriving from a given sim mean what we think is only answerable on the rig. See the automatic
messages section of the root `README.md` for the dashboard properties to watch there.

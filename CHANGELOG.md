# Changelog

## Unreleased

### Added

**Two new message variables: `{fuel}` and `{fuelpercent}`** — fuel or energy remaining, one decimal
(e.g. `12.3`, in the unit the game reports) and as a whole percent of the tank (e.g. `47`). Both
show `--` before the game is running. Fuel is quantized to 0.1 L / 1% before it reaches the message
snapshot, so the continuous value cannot turn the ~60 Hz telemetry path into an allocator.

**"I complete a lap" trigger.** A message can now send itself every time the lap counter advances —
including laps the game records no time for, where `{laptime}` renders `--`. The trigger edges on
`CurrentLap` rather than the lap time, and fires on the same telemetry tick that observed the new
lap count, so a message can no longer carry the *previous* lap's time the way a SimHub-side event
bound to the send action could.

## v0.2.0 — Automatic messages

Messages can now **send themselves** from telemetry. Everything below is additive: a settings file
from v0.1.x loads unchanged and every message stays button-only until you say otherwise.

### Added

**Automatic triggers.** Each message gets an optional trigger, and still works on its bound button:

| Trigger | Fires when |
| --- | --- |
| A flag comes out | The flag you pick is raised |
| I enter the pit lane | You cross into the pit lane |
| I leave the pit lane | You rejoin the track |
| I beat my best lap | You improve on your own session best |

**Flag choice**, including four that come from iRacing's own telemetry because SimHub's portable
data has no equivalent: caution / full-course yellow, 10 to go, 5 to go, one lap to green. No extra
plugin is needed — SimHub already ships the iRacing SDK. These are labelled `(iRacing)` and are
inert in other sims.

**Per-message session filter** — Practice / Qualifying / Race / Other. New messages default to
**Race only**. "Other" covers warmup, hotlap, testing and any session name we can't classify;
nothing unrecognised is ever treated as a race.

**Three new message variables:** `{lap}`, `{position}`, and `{laptime}` (formatted `m:ss.fff`).

**Global switches on the General tab:** "Automatic messages enabled" (separate from the plugin
master switch, so you can silence triggers without losing button messages), plus independent
"allow during replays" and "allow while spectating" — both **off** by default.

**Diagnostic dashboard properties** for working out why a trigger did or didn't fire:
`TriggerArmed`, `SessionKind`, `LastTriggerMatched`, `IRacingRawActive`.

**A test suite.** 158 unit tests over the trigger engine, settings model and message variables, and
a `tools/SmokeTest` console app covering the WPF settings panel and the real HTTP send path — the
two things unit tests can't reach.

### Changed

- **Messages are capped at 10.** All ten bindable actions are registered at startup, so a message
  you add is bindable immediately. This removes the grow-the-pool-at-runtime mechanism and with it
  the "restart SimHub to finish adding buttons" banner and the General-tab restart button.
- **Automatic sends are at least 5 seconds apart**, regardless of the per-message cooldown. Button
  presses are unaffected.
- **`{flag}` now names the flag itself** when the game provides no label for it — iRacing sets
  `Flag_Orange` for a meatball while leaving `Flag_Name` blank. Several flags join with `+`.
- **The variable list moved to the Help tab** as a readable table; the Messages tab keeps a pointer.
- **The version lives only in `AssemblyInfo.cs`** and is read by reflection at startup, so the log
  line can no longer drift from the assembly.

### Behaviour worth knowing

These are deliberate, and each one exists because the alternative was wrong on a real sim rig:

- **Getting into the car does not count as entering the pit lane**, even though the car is sitting
  in the box. A pit entry requires having actually driven.
- **A reset or tow to the pits does not count either.** A reset lands you in your box; driving in
  passes through the pit lane first.
- **Leaving the pits always counts**, including the first pull-out of a session.
- **The first timed lap of a session does not fire "I beat my best lap"** — it requires a previous
  best to improve on.
- **Triggers fire on the change, not the state.** A yellow that stays out sends once.
- **A trigger never fires on the first reading** after the game starts or the session changes; that
  reading only establishes a baseline.

### Fixed

- A single bad best-lap sample (a transient `0` or an out-of-range sentinel) no longer poisons the
  baseline, which used to silently swallow every later personal best for the rest of the session.
- Corrupt persisted enum values no longer crash the settings panel on open.
- `"TargetDestinationIds": null` in a settings file no longer throws on the button send path.

### Notes

- Telemetry is read from local shared memory, so triggers only work on the machine running the sim.

---

## Earlier releases

See the [tags](../../tags) for v0.1 through v0.1.5a: wheel-button messages, Discord and custom
webhook destinations, the `{flag}` variable, the Help tab, native SimHub press types, and
transient-only retry.

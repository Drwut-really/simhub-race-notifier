# Architecture

For anyone changing this plugin — including future me. Most of what follows is not obvious from
reading the code, and several points are invariants that will break subtly rather than loudly.

## The shape

```
                DataUpdate (SimHub data thread, ~60 Hz)
                              │
        ┌─────────────────────┴──────────────────────┐
        │                                            │
  read flags/pit ONCE                          IRacingRawReader
  (normalized StatusDataBase)                  raw iRacing extras, fail-soft
        │                                            │
        ├──────────────┬─────────────────────────────┘
        │              │
  TelemetrySnapshot   TriggerState (struct)
  (volatile field)         │
  allocate on change  TriggerEngine.Evaluate(state, plan, buffer)
        │                  │            edge detection + baseline
        │           Dispatcher.FireByActionIndex(idx, "trigger", automatic: true)
        │                  │
        └──► MessageVariables.Render ◄──┘
                     │
        queue → RaceNotifierSender thread → HTTP
```

## The pure layer, and why the tests link it

`RaceNotifier/Telemetry/` and `RaceNotifier/Settings/` contain **no** `SimHub.*`,
`GameReaderCommon.*`, `iRacingSDK.*` or WPF types. That is what makes the trigger logic testable on
a machine with no sim installed.

`RaceNotifier.Tests` **links those source files** rather than referencing the plugin project. That
is deliberate twice over: the test project builds without SimHub or the WPF targets (so
`dotnet test` works), and the boundary is enforced by the compiler — leak a SimHub dependency into
either folder and the test project stops building.

Anything that must touch SimHub or iRacing lives in the plugin layer: `RaceNotifierPlugin`,
`IRacingRawReader`, `Notifications/`, `UI/`.

## Invariants in the trigger engine

`TriggerEngine.Evaluate` has a load-bearing **order**. Changing it will produce bugs that only show
up on a rig:

1. **Not running → disarm, return.** The baseline is dropped so the world is re-read on return.
2. **Not armed, or session changed → re-baseline and fire nothing.** The first reading after the
   game starts or the session changes must never fire. This is why loading into your pit box does
   not announce a pit stop.
3. **Compute the edges.**
4. **Advance the baseline BEFORE the suppression gates.** An edge that happens while replays,
   spectating or automatic messages are muted must be *consumed*, not queued — otherwise it fires
   the moment you unmute and reports something long past.
5. **Gates, then rule matching.**

Other rules that exist because a sim broke the naive version:

- **Pit edges are debounced over 3 samples (~50 ms).** `IsInPitLane` flickers for a frame on
  tow/reset/teleport in several games.
- **Entering the pit lane requires having driven** (`SpeedKmh` ≥ 5 latched per session). iRacing
  reports the game as running while you are still on the garage screen with `IsInPitLane = 0`, so
  climbing into the car raises a real `0 → 1` edge.
- **Entering the pit lane requires not already being in the box** (`IsInPit == 0`). A reset or tow
  teleports the car into its box and raises the same edge, with the pre-reset speed still reported
  for a frame or two — so speed alone cannot catch it. Where a game never populates `IsInPit` the
  guard is inert rather than disabling the trigger.
- **Best-lap improvements only update the baseline with *usable* values** (`> 0`, `< 1 h`). A
  transient `0` would otherwise poison it and swallow every later personal best.
- **Leaving the pit lane is deliberately not gated** — pulling out of the box is a real event.

See `docs/telemetry-coverage.md` for the underlying telemetry findings.

## Threading

Three threads touch this plugin:

| Thread | Does |
| --- | --- |
| SimHub data thread (~60 Hz) | `DataUpdate` → trigger evaluation → `FireByActionIndex` |
| WPF UI thread | the settings panel, mutating the settings POCO |
| `RaceNotifierSender` | one background worker draining the send queue |

Rules that keep that safe:

- **`TriggerPlan` is immutable**, deep-copied from settings on the UI thread and swapped into a
  `volatile` field. Rules hold no reference back to their `Preset`, so a settings edit cannot be
  observed half-applied mid-tick. Rebuilt from exactly two places: `Init` and `PersistSettings`.
- **The settings UI replaces lists rather than mutating them** (`ReplacePresets`,
  `ReplaceDestinations`, and the destination tick handlers). The dispatcher LINQs over those lists
  on the data thread; an in-place `Add`/`Remove` throws "Collection was modified" *there*.
  `EnsureInitialized` follows the same rule for the same reason.
- **`EnsureInitialized` is skipped on the automatic path** — it is a writer, and an automatic fire
  arrives on the data thread.
- **Nothing may escape `DataUpdate`**; the trigger block is wrapped in `try/catch`.

## Per-tick cost

`DataUpdate` runs ~60 times a second and must not allocate in steady state.

- `TriggerState` is a **struct**. A class would mean ~3600 gen0 allocations a minute.
- `TelemetrySnapshot` is a class but is only reallocated **when a value changes**. Every field in it
  is therefore **discrete** — flags, lap number, position, completed lap time. Adding a
  continuously-varying field (`CurrentLapTime`, speed, fuel) would allocate every tick and requires
  rethinking that design, not just adding a property.
- The fired-indexes `List<int>` is a reused buffer, cleared by `Evaluate`.
- Anything published as a string for a dashboard property is rebuilt **on change only** —
  `enum.ToString()` allocates on every call.

## Extension points

| To add | Do |
| --- | --- |
| A message variable | One `VariableEntry` row in `VariableCatalog`, plus a discrete field on `TelemetrySnapshot`. UI and Help pick it up automatically. |
| A flag trigger | One `FlagKind` value (bit position), a label in `SettingsControl.FlagLabels`, a name in `FlagKinds.DisplayName`, and — for iRacing-only flags — a bit mapping in `IRacingRawReader`. |
| A transport | Implement `INotifier`, add a `DestinationType` value (do **not** reuse 1), register it in `NotificationDispatcher`. |

**Every new `.cs` file needs a manual `<Compile Include=…>`** — `RaceNotifier.csproj` is an
old-style project with an explicit file list.

## Verifying a change

1. `dotnet test RaceNotifier.Tests` — needs nothing installed.
2. `tools/SmokeTest` — settings panel + real send path. See its README.
3. The rig, for anything touching telemetry semantics. Telemetry is local to the machine running the
   sim, so this cannot be done remotely; watch `SimHub.txt` and the diagnostic dashboard properties.

Steps 1 and 2 cannot tell you whether the values arriving from a given sim mean what you think.
Every behaviour rule listed above came from step 3.

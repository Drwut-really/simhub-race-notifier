# SimHub telemetry coverage & gaps (for Race Notifier variables)

This documents what SimHub exposes **natively** in its normalized telemetry layer
(`GameReaderCommon.StatusDataBase`, surfaced to plugins via `DataUpdate(..., ref GameData data)`
as `data.NewData`), and what it **misses** — so we know the ceiling for "{variable}" message
substitution when we restrict ourselves to native SimHub data.

Reflected from the installed `GameReaderCommon.dll` on 2026-06-06: **257 normalized properties.**

## What SimHub normalizes (native, cross-game)

These are portable across every game SimHub supports. Categories (not exhaustive):

- **Flags:** `Flag_Green`, `Flag_Yellow`, `Flag_Blue`, `Flag_White`, `Flag_Black`, `Flag_Orange`,
  `Flag_Checkered` (each `Int32` 0/1) and **`Flag_Name`** (`String`, combined current-flag label).
- **Position / progress:** `Position`, `PlayerLeaderboardPosition`, `CurrentLap`, `CompletedLaps`,
  `TotalLaps`, `RemainingLaps`, `CurrentSectorIndex`, `TrackPositionPercent`.
- **Timing:** `CurrentLapTime`, `LastLapTime`, `BestLapTime`, `AllTimeBest`, sector times
  (`Sector1Time`…), `DeltaToSessionBest`, `DeltaToAllTimeBest`, `SessionTimeLeft`, `SessionTypeName`.
- **Fuel / consumption:** `Fuel`, `FuelPercent`, `MaxFuel`, `EstimatedFuelRemaingLaps`,
  `InstantConsumption_*`, `FuelUnit`.
- **Car state:** `SpeedKmh`/`SpeedMph`/`SpeedLocal`, `Rpms`, `Gear`, `Throttle`/`Brake`/`Clutch`,
  `IsInPit`, `IsInPitLane`, `PitLimiterOn`, `TCActive`/`TCLevel`, `ABSActive`/`ABSLevel`,
  `DRSAvailable`/`DRSEnabled`, `EngineMap`, `BrakeBias`, `Turbo`/`ERS`/`PushToPass`.
- **Tyres / brakes:** per-corner pressure, temperature (inner/middle/outer), wear, dirt, plus
  avg/min/max rollups; brake temps per corner.
- **Opponents:** `Opponents` list, `OpponentsAhead/BehindOnTrack`, `OpponentsCount`,
  `BestLapOpponent`, class-aware variants. (Gaps to specific cars are computed from this list.)
- **Spotter:** `SpotterCarLeft/Right` (+ angle/distance).
- **Track / session:** `TrackName`, `TrackId`, `TrackLength`, `TrackConfig`, `SessionOdo`,
  `IsGameReplay`, `Spectating`.
- **Physics / motion:** orientation (pitch/roll/yaw + velocities), acceleration (surge/sway/heave),
  `GlobalAccelerationG`.
- **Environment:** `AirTemperature`, `RoadTemperature` (that's essentially it — see gaps).

## What SimHub MISSES in the normalized layer

These are commonly wanted but **not** in the cross-game `StatusDataBase`. Some exist only inside a
specific game's raw data (see next section); others aren't exposed at all.

### Flags (most relevant to this feature)
- **No waving vs. standing yellow**, and **no full-course-yellow / caution / pace** distinction. Only a
  single yellow boolean.
- **No per-sector / local yellow** state (which sector is yellow).
- **Meatball vs. penalty black are conflated.** `Flag_Orange` is the meatball (mechanical) flag;
  a disqualifying/penalty black is `Flag_Black` — but iRacing also has *furled* (warning) black,
  drive-through/stop-go context, and "repair required," none of which the normalized layer distinguishes.
- **No "one to green," "10/5 to go," green-held, start-ready/set/go** race-control states.
- `Flag_Name` is a coarse single label — good for a human-readable "current flag," not for logic that
  needs the exact race-control state.
- **`Flag_Name` does not cover every flag it has a boolean for.** Confirmed on the rig 2026-08-06:
  a meatball in iRacing sets `Flag_Orange = 1` while leaving `Flag_Name` **blank**, so a trigger
  fired correctly while `{flag}` rendered "none". `{flag}` therefore falls back to naming whichever
  `Flag_*` bits are raised (see `VariableCatalog.ResolveFlag`). Never assume `Flag_Name` is populated
  just because the corresponding `Flag_*` int is.

### Pit state (learned on the rig, 2026-08-06)
- **`IsInPitLane` is 0 on the garage screen while `GameRunning` is already true.** Climbing into the
  car raises a genuine `0 -> 1` edge that is indistinguishable from driving into the pit lane. Road
  speed is the discriminator: you cannot enter the pit lane without having driven.
- **A reset/tow teleports the car into its box**, raising the same edge, with the pre-reset speed
  still reported for a frame or two afterwards — so speed alone cannot catch it. `IsInPit` (the
  BOX, not the lane) is the discriminator: driving in passes through "in the lane, not yet in the
  box", a teleport lands in both at once.
- These two are why `TriggerState` carries `SpeedKmh` and `InPitBox` at all.

### Lap counting (and why the lap-completed trigger does not trust LastLapTime)

- **`LastLapTime` can be 0 long after laps have been driven.** Observed from the driver's seat: the
  value stays absent/zero until a *clean* timed lap is recorded, so an early message built on it
  renders `--` even though laps were completed. The lap counter, by contrast, advances on every
  line crossing regardless of whether the game recorded a usable time.
- **The `LapCompleted` trigger therefore edges on `CurrentLap`, not on any timing field.** The lap
  number is the source of truth for "a lap happened"; `{laptime}` independently renders whatever
  the game reported, `--` included. A rewind of the counter is treated as baseline recovery, not a
  completed lap; a multi-lap jump after a disconnect fires once.
- **Out-laps count.** iRacing's lap counter advances on the first line crossing after leaving the
  pits, so a lap-completed message can fire for an out lap with no recorded time.
- **Do not wire lap announcements through a SimHub-side event bound to `SendMessageN`.** Such an
  action can run before this plugin's `DataUpdate` has seen the crossing, so `{laptime}` renders
  the PREVIOUS lap (or nothing). The plugin's own trigger fires on the same data tick that observed
  the new lap count, so trigger and variables can never disagree.

### Fuel / energy (to verify on the rig)

- **`Fuel` is a float in liters for combustion cars**, and `FuelPercent` is 0-100 of the tank. What
  the normalized layer reports for *energy* cars (where the "tank" is a battery) is not yet
  confirmed — if iRacing's electric content maps energy into `Fuel`/`FuelPercent`, `{fuel}` and
  `{fuelpercent}` cover it unchanged; if not, they will read 0 and need a raw-data adapter. This is
  exactly the kind of assumption steps 1-2 cannot catch.
- **`FuelUnit` exists in the normalized layer** but is not consumed: `{fuel}` renders the bare
  number and the message author supplies the unit in text. Wiring `FuelUnit` in would mean
  formatting per-game units — added only if the rig shows it matters.
- **`EstimatedFuelRemaingLaps`** (sic — the typo is SimHub's) is a natural next variable for
  strategy messages ("{fuellaps} laps of fuel left"). It is continuous too, so it would follow the
  same quantize-before-snapshot rule.

### Other notable gaps
- **Weather:** only air & road temperature. No rain/precipitation, track wetness %, wind, humidity,
  air pressure, grip/rubber level, or forecast.
- **Tyre compound / tyre set:** not exposed (you get temps/pressures/wear, not which compound).
- **Incidents:** no incident count / "x" count or incident limit (iRacing's IncidentCount).
- **Penalties:** no drive-through / stop-go / time-penalty state.
- **Gaps in seconds** to the car directly ahead/behind are not a top-level scalar — they must be derived
  from the `Opponents` list.
- **Driver metadata:** no license / iRating / Safety Rating / team / car number in telemetry (that's
  session info, separate from `StatusDataBase`).
- **Damage semantics:** only generic `CarDamage1..5` + rollups; no per-component (engine/suspension/aero) meaning.
- **Session state machine:** `SessionTypeName` + flags only; no clean gridding/pace/racing/cooldown phase.
- **Pit service selections** (fuel added, tyres changed) aren't exposed; only `LastPitStopDuration`.

## How SimHub fills some gaps, and how far we now use it

SimHub exposes each game's **raw SDK data**. For iRacing that is reachable from a plugin via
`StatusDataBase.GetRawDataObject()`, which returns an `iRacingSDK.DataSample` — and SimHub already
ships `iRacingSDK.dll` in its own install folder, so **no third-party plugin is involved**.

**Decision, superseding the original "normalized only" rule (v0.2.0).**

Message **variables** still resolve only from the normalized `StatusDataBase`, so `{flag}`, `{lap}`,
`{position}` and `{laptime}` work identically in every SimHub-supported game.

**Automatic triggers** additionally use iRacing raw data where the normalized layer has no equivalent
at all. This is a deliberate, narrow reversal:

| Raw value | Used for | Why the normalized layer can't |
| --- | --- | --- |
| `SessionFlags & (caution\|cautionWaving)` | `Caution` trigger | Normalized has one `Flag_Yellow` boolean; it cannot tell a full-course caution from a local yellow. |
| `SessionFlags & tenToGo / fiveToGo / oneLapToGreen` | Countdown triggers | No normalized equivalent whatsoever. |
| `OnPitRoad` (a real `Boolean`) | Pit entry/exit | `IsInPitLane` is an `Int32` whose semantics vary per game reader. |

Constraints that keep this honest:
- **Isolated.** All raw access lives in `RaceNotifier/IRacingRawReader.cs`. `Telemetry\` and
  `Settings\` stay free of SimHub and iRacing types, which is what keeps the trigger engine unit
  testable with no sim installed. The test project enforces it by linking those sources.
- **Fail-soft.** Detection is by cast, not game name. Any failure — including a future SimHub
  dropping `iRacingSDK.dll` — latches the layer off and degrades to normalized-only. It never throws
  on the data thread.
- **Additive only.** The seven portable flags always come from the normalized `Flag_*` ints, even on
  iRacing. Raw only *adds* the four bits above, so edge semantics are identical across sims.
- **Not used for session type.** `SessionState` reports `Racing` during a *practice* session too, so
  it cannot distinguish a race from practice. The Practice/Qualifying/Race/Other filter therefore
  still classifies `SessionTypeName`.

**Still unavailable to non-iRacing sims:** waving vs. standing yellow, penalties, incident counts,
weather beyond air/road temp. Those would each need their own per-game raw adapter.

`SessionFlags` carries all 25 iRacing states, so `yellowWaving`, `debris`, `crossed`, `furled` and
`repair` are each roughly a one-line addition to `FlagKind` plus a bit mapping.

## Currently supported message variables

Race Notifier resolves these `{tokens}` in message text at send time (case-insensitive; unknown tokens
are left as written). The list is the single source in `RaceNotifier/Telemetry/VariableCatalog.cs`.

| Variable | Fills in | Source |
| --- | --- | --- |
| `{flag}` | current track flag (Yellow, Green, Checkered…; `none` when clear or the game isn't running) | `StatusDataBase.Flag_Name` |
| `{lap}` | current lap number (`0` when the game isn't running) | `StatusDataBase.CurrentLap` |
| `{position}` | current race position (`0` when the game isn't running) | `StatusDataBase.Position` |
| `{laptime}` | last lap time as `m:ss.fff` (`--` before a lap is completed) | `StatusDataBase.LastLapTime` |
| `{fuel}` | fuel/energy remaining, one decimal, e.g. `12.3` (in the unit the game reports; `--` before the game is running) | `StatusDataBase.Fuel`, quantized to 0.1 |
| `{fuelpercent}` | fuel/energy remaining as a whole percent of the tank, e.g. `47` | `StatusDataBase.FuelPercent`, quantized to 1% |

Every variable source must be a **discrete** value. `TelemetrySnapshot` is only reallocated when one
of its fields changes, so a continuously-varying source (`CurrentLapTime`, speed, raw fuel) would make
the ~60 Hz `DataUpdate` allocate on every tick. Fuel is the exception that proves the rule: it is
**quantized before it reaches the snapshot** — 0.1 L steps for `{fuel}`, whole-percent steps for
`{fuelpercent}` — so the quantized values change only a few times a second at worst and the
change-detector still gates reallocation. The quantization lives in `DataUpdate`; a raw fuel value
must never be stored on `TelemetrySnapshot`.

Adding a native variable is one `VariableEntry` row in the catalog — it appears in both the message
substitution and the settings-UI variables block automatically.

## Architectural constraint: telemetry is local to the sim PC

SimHub reads each game's telemetry from **local shared memory** on the machine running the sim. A SimHub
plugin therefore only sees telemetry for games running **on the same PC as SimHub**. There is **no native
SimHub mechanism to relay live telemetry into a plugin running on a different PC** (the mobile/remote
dashboards stream *rendered properties* to a viewer, not raw telemetry into another plugin's `DataUpdate`).

**Implication for testing `{flag}` with real data:** run iRacing **+** SimHub **+** the Race Notifier DLL
on the same machine (the sim rig). To observe from this dev box, watch that rig's
`...\SimHub\Logs\SimHub.txt` over the network share, or surface `Flag_Name` on a SimHub dashboard. We do
**not** need (and can't natively build) a cross-PC telemetry relay for this — the substitution engine is
unit-tested locally, and the live flag check happens where the sim runs.

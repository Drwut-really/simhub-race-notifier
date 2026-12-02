# Race Notifier for SimHub

Race Notifier is a SimHub plugin that sends preset messages to a Discord channel or any webhook. Messages can be bound to a wheel button, so they can be sent without letting go of the wheel — for example "Pitting this lap", "Need a gap", or "GG".

Messages can also send themselves. A message with a trigger posts automatically when a flag comes out, on pit lane entry or exit, or on a new personal best lap. See [Automatic Messages](#automatic-messages).

<!-- Screenshot: Race Notifier panel open in SimHub's left menu -->
![Race Notifier panel in SimHub](docs/images/01-plugin-panel.png)

## Install

No developer tools are required.

1. Download `RaceNotifier-*.zip` from the newest [release](../../releases).
2. Open the zip and copy `RaceNotifier.dll` into the SimHub folder:
   `C:\Program Files (x86)\SimHub\`
3. Restart SimHub.
4. Enable **Race Notifier** when SimHub prompts.

## Quick Start

### 1. Add a destination

A destination is where messages are sent.

1. In Discord, go to **Server Settings → Integrations → Webhooks**.
2. Create a webhook for the target channel and copy its URL.
3. In SimHub, open **Race Notifier** from the left menu.
4. On the **Destinations** tab, add a **Discord** destination and paste the URL.

<!-- Screenshot: Destinations tab with Discord webhook URL field -->
![Discord destination setup in Race Notifier](docs/images/03-add-destination.png)

### 2. Write a message

1. On the **Messages** tab, click **+ Add message**.
2. Enter the message text.
3. Tick the destination added above.
4. Switch the message on using the toggle at the left of its row.

> New messages are created switched **off**. A message that is off will not send by any method.

Race Notifier supports up to **10 messages**, and each one has a bindable button slot from the moment it is added.

**Cooldown** is the minimum time before that message can send again. It defaults to 3 seconds, which prevents a repeated button press sending twice. Each message has its own.

<!-- Screenshot: Message row expanded with text, destination, and cooldown -->
![Expanded Race Notifier message row](docs/images/04-add-message.png)

### 3. Bind it to a wheel button

1. Expand the message row and find **Bind button**.
2. Click the binding box, then press the wheel button to assign.

Bindings can also be set from SimHub's **Controls & Events** screen.

<!-- Screenshot: In-row bind button and/or Controls & Events with SendMessageN and press-type dropdown -->
![Binding a Race Notifier message to a wheel button](docs/images/05-bind-button.png)

### 4. Press the button

The message posts to Discord.

## Automatic Messages

Any message can be given a trigger instead of, or as well as, a button. Expand it on the **Messages** tab and choose an option under **Send automatically when**:

| Trigger | Sends when |
| --- | --- |
| **A flag comes out** | The selected flag is raised |
| **I enter the pit lane** | The car crosses into the pit lane |
| **I leave the pit lane** | The car rejoins the track |
| **I beat my best lap** | A lap beats the driver's own session best |
| **I complete a lap** | The lap counter advances — even when the game records no lap time for that lap |

A triggered message keeps working on its bound button, and must be switched on like any other message.

### How triggers behave

These rules prevent unintended sends:

- **Triggers fire on the change, not the state.** A yellow that stays out for five laps sends once, not continuously.
- **Entering the car does not count as a pit entry**, even though the car is in the pit box at that point. A pit entry is only recognised once the car has driven.
- **A reset or tow to the pits does not count either.** A reset places the car directly in its box, whereas driving in passes through the pit lane first, which is how the two are distinguished.
- **Pit exit always counts**, including the first time the car leaves its box in a session.
- **A personal best requires an earlier lap to beat.** The first timed lap of a session does not send.
- **A lap-completed message fires on the lap counter, not on the lap time.** Some games report no
  time for an unclean lap or an out lap, so `{laptime}` can render `--` in a lap-completed message.
  Use this trigger rather than a SimHub-side event bound to the send action — SimHub's event can run
  before the plugin has seen the new lap, which sends the *previous* lap's time.
- **The same message will not send automatically twice within 5 seconds**, even if its cooldown is lower. This prevents a fluctuating value from flooding the channel.
- **New messages are set to Race only.** To test in a practice session, tick **Practice** first.

### Only in these sessions

Each automatic message has four tickboxes: **Practice**, **Qualifying**, **Race** and **Other**.

**Other** covers warmup, hotlap, testing, and any session name the game reports that Race Notifier cannot classify. An unrecognised session is never treated as a race.

With all four unticked, the message can never send automatically. Race Notifier displays a warning in that case.

### Replays and spectating

Both are muted by default, so a replay does not re-send every flag and pit stop. They can be enabled individually on the **General** tab.

### iRacing-only flags

Four flags are read from iRacing's own telemetry, as SimHub's cross-game data has no equivalent:

- **Caution / full-course yellow**
- **10 to go**
- **5 to go**
- **One lap to green**

These are labelled `(iRacing)` in the dropdown and never fire in other sims. No additional plugin is required, as SimHub already includes the iRacing SDK.

## Message Variables

Variables can be placed anywhere in a message and are filled in as it sends.

| Variable | Fills in |
| --- | --- |
| `{flag}` | The current flag, or `none` when the track is clear. Uses the game's own name for the flag where one is provided; otherwise Race Notifier names it (for example `Meatball`), joining multiple flags with `+`. |
| `{lap}` | The current lap number. |
| `{position}` | The current race position. |
| `{laptime}` | The last lap time, for example `1:32.456`. Shows `--` until a lap is completed. |
| `{fuel}` | Fuel or energy remaining, one decimal, for example `12.3` — in the unit the game reports (liters for combustion cars). Shows `--` before the game is running. |
| `{fuelpercent}` | Fuel or energy remaining as a whole percent of the tank, for example `47`. Shows `--` before the game is running. |

For example, `PB! {laptime} on lap {lap}, P{position}` sends as `PB! 1:32.456 on lap 12, P4`.

Unrecognised text in braces is left exactly as entered. The **Help** tab lists the same variables with examples.

## Press Types

Race Notifier supports SimHub's native **short press**, **long press**, and **short-and-long press**.

1. Open SimHub's **Controls & Events** screen.
2. Find `RaceNotifierPlugin.SendMessageN`, where `N` is the message number.
3. Select the press type, then press the wheel button when prompted.

## Custom Webhooks

A custom webhook sends messages to any endpoint that accepts an HTTP `POST`.

1. On the **Destinations** tab, set **Type** to **Custom webhook**, then click **+ Add destination**. The type is chosen before adding; an existing destination cannot be converted.
2. Paste the endpoint URL.
3. Select a body format:
   - **JSON** — sends `{"content": "message text"}`. This is the default and matches Discord-style endpoints.
   - **Plain text** — sends the message text as `text/plain`.
4. Tick this destination on any message.

When **Prefix every message with my name** is enabled, custom webhooks receive the same prefix as Discord messages. If the endpoint returns an error, Race Notifier logs the status code and never the URL.

## Settings Reference

<!-- Screenshot: General tab with master on/off switch and sender prefix -->
![Race Notifier general settings tab](docs/images/06-general-tab.png)

**Messages tab**

- Messages can be added, removed, reordered and expanded, up to 10. Each can target several destinations.
- **The toggle on each row** switches that message on or off. New messages start off.
- **Cooldown** — 3 seconds by default, per message. The same message never sends automatically twice within 5 seconds.
- **Send automatically when** and **Only in these sessions** — see [Automatic Messages](#automatic-messages).
- **Warnings** indicate missing text, missing destinations, or a destination with no URL.

**General tab**

- **Plugin enabled** — the master switch, at the top of the panel. Stops all sending, including test sends, without removing the plugin from SimHub.
- **Automatic messages enabled** — stops automatic messages while button-triggered messages continue to work.
- **Also send automatic messages during replays** / **while spectating** — both off by default.
- **Prefix every message with my name** — adds the **Sender name** in front of each message, for example `[John] Pitting this lap`.

**For dashboards**

- Properties: `LastSendStatus`, `LastSendMessage`, `TriggerArmed`, `SessionKind`, `LastTriggerMatched`, `IRacingRawActive` (all prefixed `RaceNotifierPlugin.`).
- Events: `RaceNotifierPlugin.MessageSent` and `RaceNotifierPlugin.MessageFailed`, for use with SimHub sounds or LEDs.

A send that fails because of a network or server error is retried once. A rejected send is not retried; an invalid or deleted webhook URL fails immediately, and the reason is written to the log.

## Troubleshooting

The following dashboard properties report what the plugin is doing:

| Property | Reports |
| --- | --- |
| `RaceNotifierPlugin.TriggerArmed` | Whether a baseline reading has been established yet |
| `RaceNotifierPlugin.SessionKind` | The current session bucket: Practice, Qualifying, Race or Other |
| `RaceNotifierPlugin.LastTriggerMatched` | The last trigger to match, and its message. The send may still have been dropped afterwards — check `LastSendStatus` as well |
| `RaceNotifierPlugin.IRacingRawActive` | Whether the iRacing-only flags are available |

`SimHub\Logs\SimHub.txt` records button presses, matched triggers, sends, and dropped sends with the reason — such as the message being off, on cooldown, or having no destination.

The two most common causes of a message not sending:

- **The message is switched off.** New messages start that way.
- **The session filter.** New messages are **Race only** and stay silent in practice until **Practice** is ticked. This is not logged; check `SessionKind` on a dashboard instead.

## Security

Webhook URLs are secrets. Anyone holding one can post to that channel.

SimHub stores them in `SimHub\PluginsData\Common`, outside this repository. They must never be committed.

## Build From Source

This section covers building the plugin from source.

Requirements: SimHub on Windows, and Visual Studio Build Tools 2022 with the **.NET desktop build tools** workload, which includes MSBuild and the .NET Framework 4.8 targeting pack.

Point `SIMHUB_INSTALL_PATH` at the SimHub folder, keeping the trailing backslash:

```text
C:\Program Files (x86)\SimHub\
```

Build from the repo root:

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  RaceNotifier.sln /p:Configuration=Release
```

The post-build step copies the DLL and PDB into the SimHub folder.

> [!NOTE]
> **Close SimHub before building.** While SimHub is running it holds `RaceNotifier.dll` open. The copy then fails with `Sharing violation` and the installed plugin is left unchanged.

### Running the tests

```powershell
dotnet test RaceNotifier.Tests
```

No SimHub installation or running sim is required. `RaceNotifier.Tests` links the `Telemetry\` and `Settings\` sources rather than referencing the plugin project, so it builds without WPF or SimHub. This also enforces the boundary: adding a SimHub, GameReaderCommon, iRacingSDK or WPF dependency to either folder breaks the test build.

### Project docs

- [CHANGELOG.md](CHANGELOG.md) — changes in each release.
- [docs/architecture.md](docs/architecture.md) — structure, threading rules, and trigger-engine invariants. Required reading before changing the trigger logic.
- [docs/telemetry-coverage.md](docs/telemetry-coverage.md) — what SimHub's telemetry provides, what it omits, and sim-specific behaviour that affects the triggers.
- [tools/SmokeTest](tools/SmokeTest) — covers the settings panel and the live send path, which are outside the unit tests' scope.

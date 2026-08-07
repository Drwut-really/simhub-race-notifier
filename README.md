# Race Notifier for SimHub

Race Notifier lets you press a button on your wheel and send a preset message to your team's Discord channel or another webhook. Use it for quick team radio messages like "Pitting this lap", "Need a gap", or "GG" without taking your hands off the wheel.

Messages can also **send themselves**. Pick a trigger and Race Notifier posts on its own when a flag comes out, when you enter or leave the pit lane, or when you beat your best lap. See [Automatic Messages](#automatic-messages).

<!-- Screenshot: Race Notifier panel open in SimHub's left menu -->
![Race Notifier panel in SimHub](docs/images/01-plugin-panel.png)

## Install (No Building)

You do not need Visual Studio or any developer tools for this.

1. Go to the [Releases page](../../releases) and download the `RaceNotifier-*.zip` from the newest release at the top.
2. Open the zip file.
3. Copy `RaceNotifier.dll` into your SimHub folder:
   `C:\Program Files (x86)\SimHub\`
4. Restart SimHub.
5. When SimHub asks, enable **Race Notifier**.

## Quick Start

### 1. Add Your Discord Destination

A destination is where Race Notifier sends your message.

1. In Discord, open **Server Settings**.
2. Go to **Integrations**.
3. Open **Webhooks**.
4. Create a new webhook for the channel your team watches.
5. Copy the webhook URL.
6. In SimHub, open **Race Notifier** from the left menu.
7. Open the **Destinations** tab.
8. Add a **Discord** destination.
9. Paste the webhook URL.

<!-- Screenshot: Destinations tab with Discord webhook URL field -->
![Discord destination setup in Race Notifier](docs/images/03-add-destination.png)

### 2. Add a Message

1. Open the **Messages** tab.
2. Click **Add message**.
3. Type the message you want to send.
4. Pick the destination you added.
5. Set a cooldown if you want one.

Cooldown means Race Notifier waits before the same message can send again. The default is 3 seconds. This helps avoid double-sends.

You can have up to **10 messages**. Every slot is bindable the moment you add it, so you never need to restart SimHub.

You can also include variables in a message. Race Notifier replaces them with live telemetry when the message sends.

| Variable | Fills in |
| --- | --- |
| `{flag}` | The current track flag, or `none` when the track is clear. Shows the flag's own name (e.g. `Meatball`) even in games that don't provide a label for it, and joins several with `+`. |
| `{lap}` | The lap you are on. |
| `{position}` | Your race position. |
| `{laptime}` | Your last lap time, like `1:32.456`. Shows `--` until you complete a lap. |

For example, `PB! {laptime} on lap {lap}, P{position}` sends as `PB! 1:32.456 on lap 12, P4`. Anything Race Notifier does not recognise is left exactly as you typed it.

<!-- Screenshot: Message row expanded with text, destination, and cooldown -->
![Expanded Race Notifier message row](docs/images/04-add-message.png)

### 3. Bind It to a Wheel Button

Binding means telling SimHub which wheel button should send the message.

1. Find your message row.
2. Click its bind button.
3. Press the wheel button you want to use.

You can also bind messages from SimHub's **Controls & Events** screen.

<!-- Screenshot: In-row bind button and/or Controls & Events with SendMessageN and press-type dropdown -->
![Binding a Race Notifier message to a wheel button](docs/images/05-bind-button.png)

### 4. Press the Button

Press your bound wheel button. The message posts to your Discord channel.

> [!IMPORTANT]
> **Upgrading from an older version? Re-bind your buttons.**
>
> Version v0.1.5 changed how Race Notifier connects buttons to SimHub. Because of that, SimHub forgets old Race Notifier button assignments.
>
> You only need to fix this once. Click each message's bind button and press your wheel button again. You can also do the same thing in SimHub's **Controls & Events** screen.

## Press Types

Race Notifier supports SimHub's native press types:

- **Short press**
- **Long press**
- **Short and long press**

To use them:

1. Open SimHub's **Controls & Events** screen.
2. Find the control named `RaceNotifierPlugin.SendMessageN`.
3. Replace `N` with the message number you want to bind.
4. Pick the press type you want.
5. Press your wheel button when SimHub asks.

## Automatic Messages

A message does not have to wait for a button. Expand it on the **Messages** tab and pick something under **Send automatically when**:

| Trigger | Sends when |
| --- | --- |
| **A flag comes out** | The flag you pick appears. |
| **I enter the pit lane** | You cross into the pit lane. |
| **I leave the pit lane** | You rejoin the track. |
| **I beat my best lap** | You go faster than your own best lap this session. |

The message still works on its bound button as well. You do not have to choose.

### Things Worth Knowing

- **Triggers fire on the change, not the state.** A yellow that stays out for five laps sends once, not every second.
- **Getting into the car does not send "entering pit"**, even though the car is sitting in the pit box at that moment. Race Notifier only counts a pit entry once you have actually driven.
- **Resetting or being towed to the pits does not send "entering pit"** either. A reset drops you straight into your box; driving in passes through the pit lane first, and that is how Race Notifier tells them apart.
- **Leaving the pits always counts**, including the first time you pull out of your box at the start of a session.
- **"I beat my best lap" needs a lap to beat.** The first timed lap of a session does not send.
- **Automatic sends are at least 5 seconds apart**, even if you set a lower cooldown. This stops a flickering value from spamming your team.
- **New messages start as Race only.** If you are testing in a practice session, tick **Practice** or nothing will send.

### Only In These Sessions

Each automatic message has four tickboxes: **Practice**, **Qualifying**, **Race** and **Other**.

**Other** covers warmup, hotlap, testing, and any session name your game reports that Race Notifier cannot classify. Nothing unrecognised is ever treated as a race.

If you untick all four, the message can never send automatically. Race Notifier warns you when that happens.

### Replays And Spectating

Both are muted by default, so watching a replay does not re-broadcast every flag and pit stop to your team. Turn them on individually under **General** if you want them.

### iRacing-Only Flags

Four flags come from iRacing's own telemetry, because SimHub's portable data has no equivalent:

- **Caution / full-course yellow**
- **10 to go**
- **5 to go**
- **One lap to green**

These are labelled `(iRacing)` in the dropdown. In any other sim they simply never fire. No extra plugin is needed — SimHub already ships the iRacing SDK.

There is **no red flag**. SimHub's portable telemetry does not expose one.

### If A Trigger Is Not Firing

Put these on a SimHub dashboard to see what Race Notifier thinks is happening:

| Property | Tells you |
| --- | --- |
| `RaceNotifierPlugin.TriggerArmed` | Whether the plugin has a reading to compare against yet. |
| `RaceNotifierPlugin.SessionKind` | Which session bucket you are in: Practice, Qualifying, Race or Other. |
| `RaceNotifierPlugin.LastTriggerMatched` | The last trigger that matched, and which message it was for. It may still have been dropped afterwards — check `LastSendStatus` too. |
| `RaceNotifierPlugin.IRacingRawActive` | Whether the iRacing-only flags are available. |

`SimHub\Logs\SimHub.txt` also has a line for every fire, and for every send that was skipped and why.

## Custom Webhook Destination

A custom webhook is for sending Race Notifier messages to another service that accepts a simple HTTP `POST`. This is a little more technical than Discord.

1. Open the **Destinations** tab.
2. Add a destination.
3. Set its type to **Custom webhook**.
4. Paste the endpoint URL.
5. Pick a body format:
   - **JSON (`{"content": message}`)** is the default. Use this for Discord-style endpoints and other services that expect a JSON `content` field.
   - **Plain text** sends only the message text as `text/plain`.
6. Pick this destination from any message row.

The sender prefix from the **General** tab also applies to custom webhook messages. If the webhook returns a non-2xx response, Race Notifier logs the status code. It never logs the webhook URL.

## Settings Reference

<!-- Screenshot: General tab with master on/off switch and sender prefix -->
![Race Notifier general settings tab](docs/images/06-general-tab.png)

- **Messages**: Add, remove, collapse, expand, reorder, and enable messages, up to 10. Each message can target one or more destinations.
- **Message warnings**: Race Notifier warns you about missing text, missing destinations, or missing webhook details.
- **Per-message cooldown**: The default is 3 seconds. Automatic sends are never closer together than 5 seconds.
- **Automatic trigger**: Per message. See [Automatic Messages](#automatic-messages).
- **Sender prefix**: Adds text before each message. For example, `[John] Pitting this lap`.
- **Master on/off switch**: Turns Race Notifier sending on or off without unloading the plugin. This affects button sends and test sends.
- **Automatic messages on/off switch**: Silences every trigger without touching your button messages.
- **Allow during replays / while spectating**: Both off by default.
- **Automatic retry**: Race Notifier tries once more after a failed send.
- **Dashboard properties**: `RaceNotifierPlugin.LastSendStatus`, `LastSendMessage`, `TriggerArmed`, `SessionKind`, `LastTriggerMatched` and `IRacingRawActive`.
- **Dashboard events**: `RaceNotifierPlugin.MessageSent` and `RaceNotifierPlugin.MessageFailed`. You can use these with SimHub sounds, LEDs, or dashboards.
- **SimHub look and feel**: Race Notifier uses SimHub's native interface style.

## Security

Webhook URLs are secrets. Anyone with the URL may be able to post messages to that webhook.

SimHub stores webhook URLs at runtime in:

```text
SimHub\PluginsData\Common
```

Do not commit webhook URLs to this repository.

## Build From Source

This section is for developers.

Requirements:

- SimHub on Windows.
- .NET Framework 4.8 runtime.
- Visual Studio Build Tools 2022 with the **.NET desktop build tools** workload. This includes MSBuild and the .NET Framework 4.8 targeting pack.

The project resolves SimHub assemblies through the `SIMHUB_INSTALL_PATH` environment variable.

Example:

```text
C:\Program Files (x86)\SimHub\
```

Keep the trailing backslash.

Build from the repo root:

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  RaceNotifier.sln /p:Configuration=Release
```

The post-build step copies `RaceNotifier.dll` and `RaceNotifier.pdb` into your SimHub folder. Restart SimHub and enable the plugin when prompted.

> [!NOTE]
> **Close SimHub before building.** While SimHub is running it holds `RaceNotifier.dll` open, so the copy fails with `Sharing violation` and you keep testing the old build.

### Running The Tests

The trigger logic is covered by unit tests that need no SimHub install and no sim running:

```powershell
dotnet test RaceNotifier.Tests
```

`RaceNotifier.Tests` links the `Telemetry\` and `Settings\` sources rather than referencing the plugin project, so it builds without WPF or SimHub. That is also a guard: if anything in those folders picks up a SimHub, GameReaderCommon, iRacingSDK or WPF dependency, the test project stops compiling.

### Project Docs

- [CHANGELOG.md](CHANGELOG.md) — what changed in each release.
- [docs/architecture.md](docs/architecture.md) — how the plugin is put together, the threading rules, and the trigger-engine invariants. Read this before changing the trigger logic.
- [docs/telemetry-coverage.md](docs/telemetry-coverage.md) — what SimHub's telemetry does and doesn't give us, and the quirks we found on a real rig.
- [tools/SmokeTest](tools/SmokeTest) — covers the settings panel and the real send path, which the unit tests deliberately don't.

## Roadmap

- More automatic triggers — iRacing exposes 25 flag states, including red, waving yellow, debris and repair.
- Optional sound presets when a message sends.
- Optional telemetry-enriched messages, such as fuel.

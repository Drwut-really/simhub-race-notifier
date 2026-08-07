# Race Notifier for SimHub

Send a preset message to your team's Discord channel — or any webhook — without taking your hands off the wheel. Bind it to a wheel button for things like "Pitting this lap", "Need a gap", or "GG".

Messages can also **send themselves**. Give one a trigger and it posts on its own when a flag comes out, when you enter or leave the pit lane, or when you beat your best lap. See [Automatic Messages](#automatic-messages).

<!-- Screenshot: Race Notifier panel open in SimHub's left menu -->
![Race Notifier panel in SimHub](docs/images/01-plugin-panel.png)

## Install

No developer tools needed.

1. Download `RaceNotifier-*.zip` from the newest [release](../../releases).
2. Open the zip and copy `RaceNotifier.dll` into your SimHub folder:
   `C:\Program Files (x86)\SimHub\`
3. Restart SimHub.
4. Enable **Race Notifier** when SimHub asks.

## Quick Start

### 1. Add a destination

A destination is where your messages go.

1. In Discord, go to **Server Settings → Integrations → Webhooks**.
2. Create a webhook for the channel your team watches, and copy its URL.
3. In SimHub, open **Race Notifier** from the left menu.
4. On the **Destinations** tab, add a **Discord** destination and paste the URL.

<!-- Screenshot: Destinations tab with Discord webhook URL field -->
![Discord destination setup in Race Notifier](docs/images/03-add-destination.png)

### 2. Write a message

1. On the **Messages** tab, click **+ Add message**.
2. Type your message.
3. Tick the destination you just added.

You get up to **10 messages**, and each one is bindable the moment you add it — no restarting SimHub.

The **cooldown** is how long the message waits before it can send again. Three seconds by default, which stops a fumbled button press sending twice.

<!-- Screenshot: Message row expanded with text, destination, and cooldown -->
![Expanded Race Notifier message row](docs/images/04-add-message.png)

### 3. Bind it to a wheel button

1. Find your message row and click its bind button.
2. Press the wheel button you want to use.

You can also do this from SimHub's **Controls & Events** screen.

<!-- Screenshot: In-row bind button and/or Controls & Events with SendMessageN and press-type dropdown -->
![Binding a Race Notifier message to a wheel button](docs/images/05-bind-button.png)

### 4. Press it

Your message posts to Discord.

> [!IMPORTANT]
> **Upgrading from before v0.1.5? Re-bind your buttons once.**
>
> v0.1.5 changed how Race Notifier talks to SimHub, and SimHub forgets the old button assignments. Click each message's bind button and press your wheel button again. You only need to do this once.

## Automatic Messages

A message doesn't have to wait for a button. Expand it on the **Messages** tab and choose something under **Send automatically when**:

| Trigger | Sends when |
| --- | --- |
| **A flag comes out** | The flag you picked is raised |
| **I enter the pit lane** | You cross into the pit lane |
| **I leave the pit lane** | You rejoin the track |
| **I beat my best lap** | You go faster than your own best this session |

The message still works on its bound button too. You don't have to choose.

### How triggers behave

Some of these look surprising until you know why they're there. Each one exists because the obvious alternative got it wrong on a real rig.

- **Triggers fire on the change, not the state.** A yellow that stays out for five laps sends once, not every second.
- **Getting into the car doesn't count as entering the pit lane**, even though the car is sitting in the box at that moment. A pit entry only counts once you've actually driven.
- **Resetting or being towed to the pits doesn't count either.** A reset drops you straight into your box; driving in passes through the pit lane first, and that's how Race Notifier tells them apart.
- **Leaving the pits always counts**, including the first time you pull out at the start of a session.
- **"I beat my best lap" needs a lap to beat.** Your first timed lap of a session doesn't send.
- **Automatic sends are at least 5 seconds apart**, even if the cooldown is lower. This stops a flickering value spamming your team.
- **New messages start as Race only.** Testing in a practice session? Tick **Practice** first, or nothing will send.

### Only in these sessions

Every automatic message has four tickboxes: **Practice**, **Qualifying**, **Race** and **Other**.

**Other** covers warmup, hotlap, testing, and any session name your game reports that Race Notifier can't classify. Nothing unrecognised is ever treated as a race.

Untick all four and the message can never send automatically — Race Notifier warns you when that happens.

### Replays and spectating

Both are muted by default, so watching a replay doesn't re-broadcast every flag and pit stop to your team. Turn them on individually on the **General** tab.

### iRacing-only flags

Four flags come from iRacing's own telemetry, because SimHub's cross-game data has no equivalent:

- **Caution / full-course yellow**
- **10 to go**
- **5 to go**
- **One lap to green**

They're labelled `(iRacing)` in the dropdown and simply never fire in other sims. No extra plugin needed — SimHub already ships the iRacing SDK.

There is **no red flag**, because SimHub's cross-game telemetry doesn't expose one.

## Message Variables

Type these anywhere in a message and Race Notifier fills them in as it sends.

| Variable | Fills in |
| --- | --- |
| `{flag}` | The current flag, or `none` when the track is clear. Names the flag itself (e.g. `Meatball`) even in games that give it no label, and joins several with `+`. |
| `{lap}` | The lap you're on. |
| `{position}` | Your race position. |
| `{laptime}` | Your last lap time, like `1:32.456`. Shows `--` until you finish a lap. |

So `PB! {laptime} on lap {lap}, P{position}` sends as `PB! 1:32.456 on lap 12, P4`.

Anything Race Notifier doesn't recognise is left exactly as you typed it. The **Help** tab has the same list with examples.

## Press Types

Race Notifier supports SimHub's native **short press**, **long press**, and **short-and-long press**.

1. Open SimHub's **Controls & Events** screen.
2. Find `RaceNotifierPlugin.SendMessageN`, where `N` is your message number.
3. Choose the press type, then press your wheel button when asked.

## Custom Webhooks

For sending to something other than Discord — anything that accepts an HTTP `POST`. A bit more technical.

1. On the **Destinations** tab, add a destination and set its type to **Custom webhook**.
2. Paste the endpoint URL.
3. Choose a body format:
   - **JSON** — sends `{"content": "your message"}`. The default, and what Discord-style endpoints expect.
   - **Plain text** — sends just the message text as `text/plain`.
4. Tick this destination on any message.

The sender prefix applies here too. If the endpoint returns a non-2xx response, Race Notifier logs the status code — never the URL.

## Settings Reference

<!-- Screenshot: General tab with master on/off switch and sender prefix -->
![Race Notifier general settings tab](docs/images/06-general-tab.png)

**Messages tab**

- Add, remove, reorder, expand and enable messages, up to 10. Each can target several destinations.
- **Cooldown** — 3 seconds by default. Automatic sends are never closer than 5 seconds apart.
- **Automatic trigger** and **session filter** — see [Automatic Messages](#automatic-messages).
- **Warnings** flag missing text, missing destinations, or a destination with no URL.

**General tab**

- **Plugin enabled** — the master switch. Stops every send, including test sends, without unloading the plugin.
- **Automatic messages enabled** — silences every trigger while leaving your button messages alone.
- **Allow during replays / while spectating** — both off by default.
- **Sender prefix** — puts your name in front of each message, e.g. `[John] Pitting this lap`.

**For dashboards**

- Properties: `LastSendStatus`, `LastSendMessage`, `TriggerArmed`, `SessionKind`, `LastTriggerMatched`, `IRacingRawActive` (all prefixed `RaceNotifierPlugin.`).
- Events: `RaceNotifierPlugin.MessageSent` and `MessageFailed` — hook these up to SimHub sounds or LEDs.

Failed sends are retried once automatically.

## Troubleshooting

If an automatic message isn't arriving, put these on a SimHub dashboard:

| Property | Tells you |
| --- | --- |
| `TriggerArmed` | Whether the plugin has a reading to compare against yet |
| `SessionKind` | Which bucket you're in: Practice, Qualifying, Race or Other |
| `LastTriggerMatched` | The last trigger that matched, and which message. It may still have been dropped afterwards — check `LastSendStatus` too |
| `IRacingRawActive` | Whether the iRacing-only flags are available |

`SimHub\Logs\SimHub.txt` has a line for every send, and for every send that was skipped and why.

The most common cause is the session filter: new messages are **Race only**, so they stay silent in practice until you tick **Practice**.

## Security

Webhook URLs are secrets — anyone holding one can post to that channel.

SimHub keeps them in `SimHub\PluginsData\Common`, outside this repository. Never commit one.

## Build From Source

For developers.

You'll need SimHub on Windows, the .NET Framework 4.8 runtime, and Visual Studio Build Tools 2022 with the **.NET desktop build tools** workload.

Point `SIMHUB_INSTALL_PATH` at your SimHub folder, keeping the trailing backslash:

```text
C:\Program Files (x86)\SimHub\
```

Then build from the repo root:

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  RaceNotifier.sln /p:Configuration=Release
```

The post-build step copies the DLL and PDB into SimHub for you.

> [!NOTE]
> **Close SimHub first.** While it's running it holds `RaceNotifier.dll` open, so the copy fails with `Sharing violation` — and you carry on testing the old build without noticing.

### Running the tests

```powershell
dotnet test RaceNotifier.Tests
```

No SimHub install or running sim required. `RaceNotifier.Tests` links the `Telemetry\` and `Settings\` sources instead of referencing the plugin project, so it builds without WPF or SimHub — which also makes the boundary self-enforcing: if anything in those folders picks up a SimHub, GameReaderCommon, iRacingSDK or WPF dependency, the test project stops compiling.

### Project docs

- [CHANGELOG.md](CHANGELOG.md) — what changed in each release.
- [docs/architecture.md](docs/architecture.md) — how it fits together, the threading rules, and the trigger-engine invariants. Read this before touching the trigger logic.
- [docs/telemetry-coverage.md](docs/telemetry-coverage.md) — what SimHub's telemetry does and doesn't give us, and the quirks we found on a real rig.
- [tools/SmokeTest](tools/SmokeTest) — covers the settings panel and the real send path, which the unit tests deliberately don't.

## Roadmap

- More automatic triggers — iRacing exposes 25 flag states, including red, waving yellow, debris and repair.
- Optional sound presets when a message sends.
- More telemetry variables, such as fuel.

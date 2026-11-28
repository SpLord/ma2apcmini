# ma2apcmini

Control a **grandMA2** lighting console from an **Akai APC mini** (or **APC mini mk2**) MIDI grid controller, with LED feedback. Runs on Windows, macOS or Linux as a small Node.js process that talks to the console's Web Remote over WebSocket.

> **Fork notice.** This is [SpLord/ma2apcmini](https://github.com/SpLord/ma2apcmini), a fork of the original project by [ArtGateOne](https://github.com/ArtGateOne/ma2apcmini). All credit for the original code, MIDI/MA2 protocol work and color decoding goes to ArtGateOne. This fork adds an audit pass with auto-reconnect, more defensive error handling, and a tidier README — see *Changes in this fork* below.

---

## Native app (Windows + macOS) — new in 3.0

![ma2apcmini app](docs/mk2-wing1.png)

A desktop app that replaces the Node scripts: no Node.js, no terminal window. Download it from the [releases](https://github.com/SpLord/ma2apcmini/releases) (`vapp-…`):

- **Windows:** unzip `ma2apcmini-…-windows-x64.zip`, run `ma2apcmini.exe`. The build is not code-signed yet, so SmartScreen asks once: *More info → Run anyway*.
- **macOS:** `…-macos-arm64.zip` (Apple Silicon) or `…-macos-x64.zip` (Intel). Move `ma2apcmini.app` to *Applications*. It is not notarized yet, so macOS blocks the first start: *System Settings → Privacy & Security → Open Anyway*. Allow *Local Network* access when macOS asks.

What it does:

- Detects APC mini (mk1) and APC mini mk2 (port name + MIDI identity reply) and shows a live replica of the device with the same LED colors.
- Pads, buttons and faders on the replica are clickable — they reach grandMA2 exactly like the real controls, also with no device plugged in.
- All settings in the window (desk IP, user, executor area, page select, colors, device/MIDI port); stored in `%APPDATA%\ma2apcmini` / `~/Library/Application Support/ma2apcmini`, log file next to them.
- Keeps running in the tray/menu bar (green/amber/red icon), optional start with the computer.
- Same never-give-up behavior as 2.3.0: reconnects to grandMA2 and reopens the APC mini after any outage.
- `--demo` starts a simulated desk on the same computer, to try everything without grandMA2.

Executor areas (*Bereich*): Wing 1, Wing 2, Wing 3 (as in the mk1 script), *Volles Raster* (all 64 pads = executors 101–178, as mk2 wing 3) and *Volles Raster, Fader 16–24* (the former Faders edition).

Error tracking: release builds report crashes to our Bugsink (Sentry protocol); the DSN is baked in from the repo secret `SENTRY_DSN` at build time, or taken from the `SENTRY_DSN` environment variable. Dev builds without DSN report nothing. Device or desk outages are not reported — they are normal.

Building: `app/` is a .NET 10 solution (`Ma2ApcMini.Core` protocol/mapping/LED logic, `Ma2ApcMini.Midi` DryWetMIDI, `Ma2ApcMini.App` Avalonia UI, `Ma2ApcMini.Tests`). `dotnet test app/Ma2ApcMini.Tests`, packages with `app/build/package.sh <version>` (runs on Linux for all three targets). CI: `.github/workflows/app.yml`; tag `vapp-<version>` publishes a prerelease. Developer ID signing via farmhaus-apple is prepared (`app/build/mac-sign.sh`) but needs a private build repo, because this repo is a public fork and farmhaus-apple is private.

The Node scripts below keep working unchanged.

---

## Hardware

- An Akai **APC mini** *or* **APC mini mk2** (both supported by separate scripts).
- A computer running grandMA2 onPC, or network access to a grandMA2 console.
- USB cable from the APC mini to the host running this script.

The mk2 version supports the full RGB pad palette; the original mk1 uses the limited green/red/yellow LED set.

## Requirements

- **grandMA2** 3.3+ with the **Web Remote** feature enabled. The very old MA2 onPC (e.g. 3.1.2.5) has no Web Remote and will **not** work.
- **Node.js 14.17.0 or newer** ([download](https://nodejs.org/)).
- A user account on the grandMA2 console named `apcmini` with password `remote` (the script logs in with these credentials — see *Configuration* if you want to change them).

## Quick start

```bash
git clone https://github.com/SpLord/ma2apcmini.git
cd ma2apcmini/ma2apcmini
npm install
```

Then on the console side:

1. Start grandMA2.
2. Add a user `apcmini` with password `remote`.
3. Open **Setup ▸ Console ▸ Global Settings** and enable **Web Remote (Login enabled)**.

Plug in your APC mini and run the script that matches your hardware:

| Pad | Command |
| --- | --- |
| APC mini (mk1)  | `npm start` (or `node ma2apcmini.js`) |
| APC mini mk2    | `npm run start:mk2` |
| APC mini mk2 — Faders edition (wing 3 default) | `npm run start:mk2-faders` |

The script prints all detected MIDI inputs and outputs at startup, so you can confirm the device names. If nothing happens, see *Troubleshooting* below.

## Configuration

Open the script that matches your hardware in any text editor. The config block lives at the top:

### Common (all variants)

| Variable | Default | Meaning |
| --- | --- | --- |
| `MA2_URL` | `ws://127.0.0.1:80/` | WebSocket URL of the grandMA2 console. Change to `ws://<console-ip>:80/` to talk to a separate console. |
| `wing` | `1` | Which executor wing to mirror. See *Wing modes*. |
| `pageselect` | `1` (mk2) / `2` (mk1) | `0` = off, `1` = scene-launch buttons change exec page only, `2` = exec page **and** fader page together. |
| `midi_in` / `midi_out` | `APC MINI` / `APC mini mk2` | Exact MIDI device names as listed at startup. |

### mk2 only

| Variable | Default | Meaning |
| --- | --- | --- |
| `control_onpc_page` | `1` | When `1`, page-select buttons also send MA2 commands to switch the on-screen executor page. |
| `brightness` | `6` | Pad brightness `0`–`6`, only used in `autocolor=0`. |
| `color_scheme` | `0` | `0` = Default (Amber/Green), `1` = Dark (Gray/Green), `2` = Extra (Blue/Red). Only used in `autocolor=0`. |
| `autocolor` | `3` | LED color source — see *Autocolor modes*. |
| `blink` | `0` | `1` = let running executors blink (only in `autocolor=0`). |

### Autocolor modes (mk2)

| Mode | Behavior |
| --- | --- |
| `0` | Two-color scheme (configurable). Solid LEDs for programmed/empty/running. |
| `1` | Each pad LED matches the executor's **appearance** color (closest match in the APC mini mk2 palette). Brightness is fixed. |
| `2` | Full RGB via SysEx — pad shows the executor color exactly. Running pads get extra brightness. |
| `3` | Hybrid: `2`-color for executors that have no appearance set, full RGB otherwise. *(Default — usually what you want.)* |

## Wing modes

The `wing` setting determines which executors are visible on the 8×8 grid.

### wing = 1 (default)

Executor matrix (3 × 5 view):

```
101 - 108
116 - 123
131 - 138
   ...
176 - 183
```

Faders: `1`–`8` plus grand master.

### wing = 2

Executor matrix:

```
108 - 115
123 - 130
139 - 145
   ...
183 - 190
```

Faders: `8`–`15` plus Speed Master 1; the shift button **learns** Speed Master 3.

### wing = 3

Executor matrix (extended layout):

```
131 - 140
141 - 150
151 - 160
   ...
181 - 190
```

Faders: `16`–`23` plus grand master.

## Pad layout (mk1)

- **Executor matrix** (top 6 × 8): yellow if programmed, green if running.
- **Fader rows** (3 × 8): yellow if programmed, green if running.
- **Scene-launch buttons** (right side): page select 1–5.
- **Last fader**: grand master.

mk2 is similar but uses the full RGB palette via SysEx — the pads pick up the executor's appearance color.

## Tips

Turn off the autofix option for action buttons so the script can drive them — in the MA2 command line:

```
Assign Executor 101 Thru 190 /Autofix = "Off"
```

For multi-row executors, use the latest variant of the script — older versions had trouble with combined executors.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| `APC mini "..." not found - waiting for it` | The controller isn't plugged in yet, or the name doesn't match. The script keeps waiting and picks it up as soon as it appears. If it never does, copy the exact name from the list printed at startup into `midi_in` / `midi_out`. |
| `Please run MA2, enable Remote Login...` | The Web Remote isn't running, or the user `apcmini` / password `remote` doesn't exist. The script keeps retrying every 15 s. |
| The window is open but nothing happens, no new log lines (Windows) | Someone clicked into the console window and Windows *QuickEdit* froze the program (the title starts with "Select"/"Auswählen"). Press `Esc` or `Enter`. Permanent fix: right-click the title bar → Properties → uncheck *QuickEdit Mode*. |
| Pads stop reacting after a while | Check the `[status]` line (every 5 min). `APC mini: not connected` or `stopped answering` → USB problem: disable USB selective suspend / power saving for the port, avoid unpowered hubs. `grandMA2: offline, retrying` → network/console. Both recover automatically. |
| `Connection Error` repeating | The console's IP isn't reachable. Check `MA2_URL` and that the console is on the same network. The script will keep retrying with backoff (2s → 30s). |
| LEDs work briefly, then go dark and reconnect | The console rebooted, lost network, or the Web Remote was reset. Reconnect should kick in automatically. If it gets stuck, please file a bug. |
| Drops once, then sits forever doing nothing | Make sure you're on the fork, not the original — the upstream version exits on disconnect by design. |

## Limitations

- Will **not** work with old MA2 onPC versions that lack Web Remote (e.g. 3.1.2.5).
- The login uses a hard-coded MD5 hash of the password `remote`. If your console requires a different password, edit the `password` field in the login send line.

## Changes in this fork

Compared to upstream `v2.1.4`, this fork adds:

- **Never gives up (2.3.0)** — the script no longer exits when grandMA2 is closed, remote login is off, the connection limit is reached or the login is refused; it logs the reason and keeps retrying. Extra watchdogs catch links that look open but are dead: connect timeout (8 s), login timeout (10 s) and a *stale session* check (logged in, but no executor data for 10 s → log in again).
- **APC mini supervision (2.3.0)** — the controller may be plugged in after start, unplugged and replugged, or go silent on USB power saving. The script polls the MIDI port list, probes the device with a MIDI identity request every 2 s, and reopens + repaints the pads when needed.
- **Less LED traffic (2.3.0)** — mk2 used to resend every pad colour 10× per second (hundreds of SysEx messages per second). Now only changed pads are sent, plus a full repaint every 30 s.
- **Status line (2.3.0)** — every 5 minutes: grandMA2 state, age of the last executor data, last key press on the APC, LED messages/min. Version is printed at startup.

- **Heartbeat + watchdog** — a 1.25s keepalive ping plus a 5s silence-detector force-closes the socket so the reconnect logic actually fires when the network drops. Without this the upstream code (and a "naive" reconnect) can sit in a half-dead socket for hours before TCP keepalive kicks in.
- **Auto-reconnect** on grandMA2 disconnect (exponential backoff 2 → 30 s) — both mk1 and mk2 stay alive instead of exiting on the first hiccup.
- **Spec-aligned WebSocket URL** — uses the official `?ma=1` query parameter the MA2 web remote uses.
- **Connection-limit detection** — handles the `connections_limit_reached` response type with a clear log instead of looping forever in failed login.
- **Clean session shutdown** — sends the spec-defined `{requestType:"close",...}` before tearing down the socket on SIGINT/SIGTERM.
- **Signal handlers** (SIGINT / SIGTERM / SIGHUP) for clean shutdown without leaving LEDs lit.
- **mk2 startup-check fix**: the "MIDI OUT not found" error path used to throw a `ReferenceError` instead of showing the friendly message.
- **Color-velocity map** de-duplicated: seven common HEX values (#FF0000, #00FF00, #0000FF, …) were silently mapped to animation patterns; pads now show the intended solid colors.
- **Defensive parsing** of `playbacks` payloads — a malformed reply no longer crashes the process; it logs once and recovers on the next tick.
- **Tighter scoping**: removed implicit globals, replaced bitwise-OR with logical-OR in the fader debounce, and tracked the polling timer so it can be cleared on disconnect.
- **README** rewritten in proper Markdown.
- **package.json** with real metadata and `npm start` scripts.

See `git log` for the per-commit detail.

## License

ISC — same as the upstream project. See [LICENSE](LICENSE) if present.

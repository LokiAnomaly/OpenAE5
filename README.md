<p align="center">
  <img src="assets/icon-256.png" width="96" alt="OpenAE5 icon">
</p>

# OpenAE5

**A small, open-source control app for the Creative Sound BlasterX AE-5 / AE-5 Plus on Windows — an alternative to Sound Blaster Command.**

OpenAE5 talks to the card through the same COM interface Creative's app uses, so you need Creative's **driver**, but not Creative's app.

Made by [Loki Δ∇Δ (LokiAnomaly)](https://github.com/LokiAnomaly/OpenAE5).

[![License: GPL-3.0-or-later](https://img.shields.io/badge/License-GPL--3.0--or--later-blue.svg)](LICENSE)
![Platform: Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)
![Architecture: 32-bit (x86)](https://img.shields.io/badge/arch-x86-555555)

> **Status:** tested by hand on an **AE-5 Plus**, and reported working by an **AE-7** owner. Other models (AE-5, AE-9, AE-3) are detected by name, but their support is untested — see [Testing status](#testing-status) and [Contributing](#contributing).

## Contents

- [Quick start](#quick-start)
- [Screenshots](#screenshots)
- [Features](#features)
- [Using OpenAE5](#using-openae5)
- [Profiles](#profiles)
- [Diagnostics](#diagnostics)
- [Building from source](#building-from-source)
- [How it works](#how-it-works)
- [Contributing](#contributing)
- [Known limitations](#known-limitations)
- [About](#about)
- [License](#license)

## Quick start

1. Install Creative's driver for your card. Sound Blaster Command is **not** required.
   Also install the [.NET 11 Desktop Runtime, **x86**](https://dotnet.microsoft.com/download/dotnet/11.0).
2. Download `OpenAE5.exe` from the [latest release](../../releases) and run it.
3. OpenAE5 lives in the system tray. Right-click the tray icon for the menu, or open the settings window.

The app is a single 32-bit executable. The exe is not code-signed, so Windows SmartScreen may warn on first run — building it yourself with [`build.cmd`](#building-from-source) avoids that.

## Screenshots

The settings window (dark theme, Windows accent colour). The same pages are available in light and follow-Windows mode.

|  |  |
| --- | --- |
| ![Output page](screenshots/output.png) <br>**Output** — Speakers / Headphones, Direct and Scout Mode, line-out mode, headphone gain and DAC filter | ![Equalizer page](screenshots/eq.png) <br>**Equalizer** — preamp and the 10 bands, clamped to ±12 dB |
| ![Effects page](screenshots/effects.png) <br>**Effects** — Surround, Crystalizer, X-Bass, Smart Volume and Dialog Plus | ![Microphone page](screenshots/microphone.png) <br>**Microphone** — Noise Reduction, echo cancellation, Smart Volume and Voice Morph |
| ![Profiles page](screenshots/profiles.png) <br>**Profiles** — save / load named settings, startup profile, start with Windows, theme and tray behaviour | ![Log page](screenshots/log.png) <br>**Log** — timestamped status and error messages, for bug reports |

## Features

### Output

- Switch between **Speakers** and **Headphones** from the tray, the quick panel, or a hotkey.
- Line-out mode (multichannel, stereo / dual headphones, multichannel pseudo 7.1).
- Headphone gain (low / normal / high, by impedance), DAC filter, and “remember headphone gain”.
- **Direct Mode** — bypasses all effects and the equalizer, and applies the direct speaker layout for the current output. The Equalizer, Effects and Microphone pages are greyed out while it is on.
- **Scout Mode** — brings out quiet sounds such as footsteps. Forced off in Direct Mode.
- Asks before switching to high headphone gain.
- Settings survive a reboot without Sound Blaster Command running.

### Equalizer and effects

- 10-band graphic EQ (31 Hz – 16 kHz) with preamp, clamped to ±12 dB like Sound Blaster Command. Like Command, the EQ is kept per output: the page edits the active output (Speakers or Headphones) and follows it when you switch.
- SBX effects: Surround, Crystalizer, X-Bass, Smart Volume (Normal / Loud / Night), and Dialog Plus.
- One-click **Reset to flat** (EQ) and **Reset to defaults** (Effects / Microphone, using the card's own default values).

- Equalizer presets (Flat, Bass boost, Treble boost, Voice clarity, V-shape, Footsteps) with a curve view.

### Automation

- A profile per output, applied when you switch to it.
- A profile per program, applied while it runs; your previous settings come back when it closes. Programs are checked every two seconds.
- Changeable global hotkeys.

### Microphone

- Noise Reduction, Acoustic Echo Cancellation (on/off), Smart Volume, and Voice Morph (formant, pitch, envelope, quiver, and contour controls).

### Appearance and profiles

- Windows 11 Settings look: left navigation, cards, toggle switches, and your Windows accent colour. Light, dark, or follow-Windows theme; Mica behind the settings window on Windows 11 22H2 or later (`mica=off` in `ui.txt` turns it off).
- Works with Windows contrast themes and screen readers.
- Named profiles for EQ, effects, microphone, gain, and DAC filter — save, load, and apply one at startup.
- Optional start with Windows (per-user Run key).
- English and German. The app follows the Windows display language; a **Language** setting on the Profiles page overrides it. The log stays in English. [Add a language](CONTRIBUTING.md#translating-openae5-no-programming-needed) by adding one text file.

## Using OpenAE5

### Tray controls

| Action | Result |
| --- | --- |
| Left-click tray icon | Open the quick panel (output, Direct/Scout, profiles) — or switch output, if you change this in **Profiles → Tray icon click** |
| Middle-click tray icon | Switch Speakers ↔ Headphones |
| Right-click tray icon | Menu: output, Direct Mode, Scout Mode, profiles, start with Windows, settings, exit |
| `Ctrl+Alt+F10` (changeable) | Switch Speakers ↔ Headphones |
| `Ctrl+Alt+F11` (changeable) | Toggle Direct Mode |

### Settings pages

| Page | What it controls |
| --- | --- |
| **Output** | Output jack, Direct Mode, Scout Mode, line-out mode, headphone gain, DAC filter |
| **Equalizer** | Preamp and the 10 EQ bands |
| **Effects** | Surround, Crystalizer, X-Bass, Smart Volume, Dialog Plus |
| **Microphone** | Noise Reduction, echo cancellation, Smart Volume, Voice Morph |
| **Profiles** | Saved profiles, startup profile, start with Windows, theme, tray behaviour |
| **Automation** | Profile per output and per program, hotkeys |
| **Log** | Timestamped status and error messages from the app; copy or clear the log (also saved to `app.log`) |
| **About** | App version, author, licence and the GitHub link |

Settings are written to the card immediately as you change them. **Turn the volume down when switching outputs** — switching can pop.

## Profiles

Profiles are plain-text files in `%APPDATA%\OpenAE5\profiles`, so they can be inspected, shared, or hand-edited.

**Stored in a profile:** EQ, SBX effects, microphone effects, headphone gain, and DAC filter. The card keeps a separate EQ for Speakers and Headphones, so a profile stores the EQ of each output you save it on (saving on the other output adds to it) and loads only the one for the active output.

**Not stored:** output (Speakers/Headphones), line-out mode, and Direct Mode. Loading a profile turns Direct Mode off first, so its values take effect.

### Safety

Every profile is **verified before anything is written to the card**:

- each line must name a parameter profiles store, with the expected type;
- values must be in range — for example, headphone gain and DAC filter are limited to 0–2 (higher values crash Sound Blaster Command), EQ values are clamped to ±12 dB, and NaN / out-of-range values are refused;
- files over 64 KB or with more than 200 lines are refused.

If any line fails, the whole profile is rejected with the reason and **nothing is changed**, so a damaged or hand-edited file can never leave the card half-configured. If a load fails part-way through, OpenAE5 rolls back to the previous settings.

The startup profile is recorded in `%APPDATA%\OpenAE5\settings.txt`; appearance choices (theme, tray click) go in `%APPDATA%\OpenAE5\ui.txt`. The app is DPI-aware (sharp at 125% and up); adding the line `dpi=off` to that file turns this off if a display setup misbehaves.

## Diagnostics

Two read-only commands help with bug reports and adding support for new cards. Both write to your desktop and never change a setting.

| Command | What it does |
| --- | --- |
| `OpenAE5.exe --dump [--redact] [endpoint]` | Writes `OpenAE5-dump.txt`: hardware ids, audio endpoints, every parameter the card exposes (type, range, default, current value), a feature-capability probe, and driver registry settings. `--redact` masks hardware ids (GUIDs and device-instance serials). |
| `OpenAE5.exe --watch [endpoint]` | Logs every change to effect and microphone parameters to `OpenAE5-watch.txt` while you use another app (e.g. Sound Blaster Command). |

```cmd
OpenAE5.exe --dump --redact
```

`OpenAE5.exe --debug` additionally logs every action and every write to the card to `%APPDATA%\OpenAE5\app.log` (and the Log page); if the app is already running, this switches it on. The log can contain profile and program names, so read it before sharing.

`OpenAE5.exe --version` and `--help` show the version and the command-line options. If the app hits an unexpected error it keeps running and appends the details to `%APPDATA%\OpenAE5\crash.log`; attach that file to bug reports.

If the card isn't found automatically, pass the endpoint id of your card's speaker output (“Speakers” on an English Windows):

```cmd
OpenAE5.exe --dump "{0.0.0.00000000}.{GUID}"
```

## Building from source

You need Windows and the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). The first build
downloads the 32-bit app host from NuGet.

```cmd
build.cmd
bin\OpenAE5.exe
```

The build must be **32-bit**: the card's COM server (`CtxHdC32.dll`) is 32-bit only, and the project file handles that (`win-x86`, warnings as errors).
To run the built exe you need the [.NET 11 Desktop Runtime, **x86**](https://dotnet.microsoft.com/download/dotnet/11.0) (the x64 one is not enough). The CPU must support x86-64-v2 (SSE4.2, POPCNT).
See [docs/NET-MIGRATION.md](docs/NET-MIGRATION.md) for why the app stays x86 and C#, and what the move to modern .NET changed.

Run the profile-verification tests (no sound card needed):

```cmd
tests\run.cmd
```

If the app can't find your card, pass its endpoint id explicitly:

```cmd
bin\OpenAE5.exe "{0.0.0.00000000}.{GUID}"
```

In PowerShell, find the id from the part of the `InstanceId` after `SWD\MMDEVAPI\`:

```powershell
Get-PnpDevice -Class AudioEndpoint -FriendlyName "*Sound Blaster*"
```

## How it works

The Creative driver registers a COM class `CtHdaMgr` (CLSID `3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3`) implementing `ISoundCore`. After `BindHardware` with an audio endpoint id, every setting is a *parameter* addressed by (feature id, param id, context) via `GetParamValue` / `SetParamValue`. `src/Com.cs` declares the interface; `src/Card.cs` wraps it.

<details>
<summary><strong>Parameter reference</strong> — features and parameters used so far</summary>

| Feature | Param | Meaning |
| --- | --- | --- |
| `0x01000001` Device Control | 15 `SelectOutput` | 1 = Speakers, 0 = Headphones |
| | 0 `LineOutConfig` | 0 Multichannel, 1 Stereo / dual headphones, 2 Multichannel pseudo 7.1 |
| | 16 `HpLoadSelect` (headphone gain) | 0 Low (16–31 Ω), 1 Normal (32–149 Ω), 2 High (150–600 Ω); 3–4 unused |
| | 21 `DacFilterTypeSelect` | 0 Fast roll-off, 1 Slow roll-off, 2 Minimum phase |
| `0x60000001` Efx Master | 2 `ThxMaster` | Master switch for all DSP effects. **Inverted: Direct Mode ON = 0, OFF = 1** |
| | 4 `VipLastState` | Bitmask the driver keeps for Command's microphone check boxes: 1 Voice Morph, 2 Noise Reduction, 4 Echo Cancellation, 8 Smart Volume. **Read-only in practice** (writing it fails with `E_FAIL`); it follows the Enable values once the microphone master is on |
| | 5 / 6 | Microphone effects master (switch it on before an Enable, as Command does) / Scout Mode master |
| `0x20000004` Noise Reduction, `0x20000010` Mic Smart Volume | 0 / 1 | Enable (bool) / strength (float 0..1) |
| `0x20000008` AEC | 0 / 1 / 2 | Enable / acoustic delay (float ms, 0..11.66) / auto delay (bool) |
| `0x20000001` Voice FX | 0 | Enable (bool) |
| | 1–3 | Formant 1–3 (float Hz: 200..800, 800..1800, 1600..2750) |
| | 4–8 | Pitch 0.25..4, envelope 0.4..2, pitch variability −1..5, quiver 0..0.2, contour 0..0.4 (floats) |
| `0x10000001` Surround, `0x10000008` Crystalizer, `0x10000020` X-Bass, `0x10000004` Smart Volume, `0x10000002` Dialog Plus | 0 | Enable (bool) |
| | 1 | Strength / level / immersion (float 0..1) |
| X-Bass | 2 | Frequency (float Hz, 10..1000) |
| Smart Volume | 2 | Mode (dword): 0 Normal, 1 Loud, 2 Night |
| `0x10000010` Graphic EQ | 0 | Enable (bool) |
| | 1 | Preamp (float dB, −12..12) |
| | 2..11 | Bands 31 Hz..16 kHz (float dB; card accepts −24..24, UI limits to ±12 like Command) |

`GetParamInfo` / `EnumParams` list everything a card supports (type, range, default) — that is how the table above was built. Contributions mapping more parameters are very welcome.

</details>

<details>
<summary><strong>Repository layout</strong></summary>

| Path | Role |
| --- | --- |
| `lang/*.lang` | All interface text, one file per language |
| `src/Lang.cs`, `tools/LangCheck.cs` | Loading translations, and checking them during the build |
| `src/Com.cs` | COM declarations for `ISoundCore`, feature and parameter ids — layout must match the driver exactly |
| `src/Card.cs` | One bound connection, typed get/set helpers, Direct Mode, endpoint discovery |
| `src/Session.cs`, `src/CardState.cs` | The card thread, and the snapshot the windows are drawn from |
| `src/Automation.cs`, `src/AutoEngine.cs` | Automatic profiles: rules and decisions, and carrying them out |
| `src/Controls.cs`, `src/Hotkey.cs`, `src/EqPresets.cs`, `src/AppLog.cs` | Hotkey box, equalizer curve, presets, persistent log |
| `src/SettingsForm.cs` | The settings window; each control is bound to one (feature, parameter) |
| `src/Profiles.cs` | Profiles, startup profile, start with Windows |
| `src/TrayApp.cs`, `src/Program.cs` | Tray icon, hotkeys, single instance |
| `src/Theme.cs`, `src/Widgets.cs` | Windows 11 Settings look: palette, fonts, Mica, owner-drawn controls |
| `src/FluentScroll.cs` | Windows 11 scroll bar, and the frame that puts it on the log and profile list |
| `src/QuickPanel.cs` | Tray flyout (output, Direct, Scout, profiles); no card logic |
| `src/Hardware.cs` | Which card and driver are installed (About page, log) |
| `src/Diagnostics.cs` | The `--dump` and `--watch` reports |
| `src/Hda.cs` | Driver-package and firmware inspection for `--dump` |
| `docs/DRIVER-NOTES.md` | Reverse-engineering notes on the Creative driver package |

</details>

## Testing status

| Model | Status |
| --- | --- |
| **AE-5 Plus** | Tested by hand: output switch, EQ, SBX effects, Direct Mode (headphones and speakers), profiles, microphone, Scout Mode |
| AE-5 | Matched by name only — untested |
| AE-7 | Reported working by an owner on Polish Windows: card recognised, features work |
| AE-9, AE-3 | Matched by name only — untested |

See [CHANGELOG.md](CHANGELOG.md) for the full per-model status and release notes.

## Contributing

The most valuable contribution is a report from a card we haven't seen:

1. Install Creative's **driver** (not Command).
2. Run `OpenAE5.exe --dump --redact` and attach the resulting `OpenAE5-dump.txt` to a **New card support** issue. Check it first — it lists device names and driver settings.
3. See [CONTRIBUTING.md](CONTRIBUTING.md) for mapping what each setting does, the code layout, and the speaker-calibrator help wanted.

Bug reports: use the bug template, include your card model and Windows version, and attach a `--dump` file if a setting looks wrong or missing. Please keep the code buildable with `build.cmd` (.NET 11 SDK).

## Known limitations

- **Speaker calibrator** (`0x10000100`) is probed in `--dump` only; its parameters are unknown and it needs a multichannel test setup.
- **AEC delay settings** (“Auto delay” and “Acoustic delay”) are not offered — writing them fails with `E_FAIL` on the AE-5 Plus, so AEC is an on/off switch only.
- **Headphones via line-out** (`HPOutputSelect`) has no working effect on the AE-5 Plus, so it is not offered.
- Microphone recording volume, boost, “Listen to this device”, and audio quality are Windows settings, not card parameters, so they are out of scope.
- RGB lighting is not planned — use [OpenRGB](https://openrgb.org).

## About

OpenAE5 was made by **Loki Δ∇Δ (LokiAnomaly)**. The source code, releases and issue tracker live at [github.com/LokiAnomaly/OpenAE5](https://github.com/LokiAnomaly/OpenAE5). The version, author and GitHub link are also shown in the app itself, on the **About** page of the settings window.

## License

GPL-3.0-or-later (GNU General Public License v3 or any later version) — see [LICENSE](LICENSE).

This is an interoperability project for hardware you own. It contains no Creative code or binaries; the interface was declared from its public COM layout. “Creative”, “Sound Blaster”, and “AE-5” are trademarks of Creative Technology Ltd. This project is not affiliated with or endorsed by Creative.

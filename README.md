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
- [License](#license)

## Quick start

1. Install Creative's driver for your card. Sound Blaster Command is **not** required.
   Also install the [.NET 11 Desktop Runtime, **x86**](https://dotnet.microsoft.com/download/dotnet/11.0).
2. Download `OpenAE5-win-x86.zip` from the [latest release](../../releases), unpack it and run `OpenAE5.exe`.
3. OpenAE5 lives in the system tray. Right-click the tray icon for the menu, or open the settings window.

The app is a single 32-bit executable. It is not code-signed, so Windows SmartScreen may warn on first run — building it yourself with [`build.cmd`](#building-from-source) avoids that.

## Screenshots

The settings window in the dark theme with the Windows accent colour. A light theme is available too.

|  |  |
| --- | --- |
| ![Output page](screenshots/output.png) <br>**Output** — output jack, Direct and Scout Mode, line-out mode, headphone gain and DAC filter | ![Equalizer page](screenshots/eq.png) <br>**Equalizer** — presets, preamp and the 10 bands, with the curve |
| ![Effects page](screenshots/effects.png) <br>**Effects** — Surround, Crystalizer, X-Bass, Smart Volume and Dialog Plus | ![Microphone page](screenshots/microphone.png) <br>**Microphone** — Noise Reduction, echo cancellation, Smart Volume and Voice Morph |
| ![Profiles page](screenshots/profiles.png) <br>**Profiles** — saved profiles, startup profile, theme and tray behaviour | ![Automation page](screenshots/automation.png) <br>**Automation** — a profile per output or program, and hotkeys |
| ![Log page](screenshots/log.png) <br>**Log** — timestamped status and error messages, for bug reports | ![About page](screenshots/about.png) <br>**About** — version and detected hardware |

## Features

### Output

- Switch between **Speakers** and **Headphones** from the tray, the quick panel, or a hotkey.
- Line-out mode (multichannel, stereo / dual headphones, multichannel pseudo 7.1).
- Headphone gain (low / normal / high, by impedance), DAC filter, and “remember headphone gain”. Asks before switching to high gain.
- **Direct Mode** bypasses all effects and the equalizer, and applies the direct speaker layout for the current output. The Equalizer, Effects and Microphone pages are greyed out while it is on.
- **Scout Mode** brings out quiet sounds such as footsteps. Forced off in Direct Mode.

### Equalizer and effects

- 10-band graphic EQ (31 Hz – 16 kHz) with preamp, clamped to ±12 dB like Sound Blaster Command. The EQ is kept per output: the page edits the active one and follows it when you switch.
- Presets (Flat, Bass boost, Treble boost, Voice clarity, V-shape, Footsteps) with a curve view.
- SBX effects: Surround, Crystalizer, X-Bass, Smart Volume (Normal / Loud / Night) and Dialog Plus.
- **Reset to flat** (EQ) and **Reset to defaults** (Effects / Microphone, using the card's own default values).

### Microphone

- Noise Reduction, Acoustic Echo Cancellation (on/off), Smart Volume, and Voice Morph (formant, pitch, envelope, quiver and contour).

### Profiles and automation

- Named profiles for EQ, effects, microphone, gain and DAC filter: save, load, and apply one at startup.
- A profile per output, applied when you switch to it.
- A profile per program, applied while it runs; your previous settings come back when it closes. Programs are checked every two seconds.
- Changeable global hotkeys, and optional start with Windows (per-user Run key).

### Appearance

- Windows 11 Fluent look with your accent colour; light, dark or follow-Windows theme.
- The sidebar folds to icons in a narrow window.
- Works with Windows contrast themes and screen readers.
- English, French, German and Russian. The app follows the Windows display language; a **Language** setting on the Profiles page overrides it. The log stays in English. [Add a language](CONTRIBUTING.md#translating-openae5-no-programming-needed) by adding one text file.

## Using OpenAE5

### Tray controls

| Action | Result |
| --- | --- |
| Left-click tray icon | Open the quick panel (output, Direct/Scout, profiles) — or switch output, if you change this in **Profiles → Tray icon click** |
| Middle-click tray icon | Switch Speakers ↔ Headphones |
| Right-click tray icon | Menu: output, Direct Mode, Scout Mode, profiles, start with Windows, settings, exit |
| `Ctrl+Alt+F10` (changeable) | Switch Speakers ↔ Headphones |
| `Ctrl+Alt+F11` (changeable) | Toggle Direct Mode |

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

The startup profile is recorded in `%APPDATA%\OpenAE5\settings.txt`; appearance choices (theme, tray click) go in `%APPDATA%\OpenAE5\ui.txt`.

## Diagnostics

Two read-only commands help with bug reports and adding support for new cards. Both write to your desktop and never change a setting.

| Command | What it does |
| --- | --- |
| `OpenAE5.exe --dump [--redact] [endpoint]` | Writes `OpenAE5-dump.txt`: hardware ids, audio endpoints, every parameter the card exposes (type, range, default, current value), a feature-capability probe, and driver registry settings. `--redact` masks hardware ids (GUIDs and device-instance serials). |
| `OpenAE5.exe --watch [endpoint]` | Logs every change to effect and microphone parameters to `OpenAE5-watch.txt` while you use another app (e.g. Sound Blaster Command). |

```cmd
OpenAE5.exe --dump --redact
```

`OpenAE5.exe --debug` additionally logs button presses, tray actions and writes to the card to `%APPDATA%\OpenAE5\app.log` (and the Log page); if the app is already running, this switches it on. The log can contain profile and program names, so read it before sharing.

`OpenAE5.exe --version` and `--help` show the version and the command-line options. If the app hits an unexpected error it keeps running and appends the details to `%APPDATA%\OpenAE5\crash.log`; attach that file to bug reports.

If the card isn't found automatically, pass the endpoint id of your card's speaker output (“Speakers” on an English Windows):

```cmd
OpenAE5.exe --dump "{0.0.0.00000000}.{GUID}"
```

The id also works without `--dump`, to start the app. In PowerShell, it is the part of the `InstanceId` after `SWD\MMDEVAPI\`:

```powershell
Get-PnpDevice -Class AudioEndpoint -FriendlyName "*Sound Blaster*"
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

### Avalonia version

`avalonia\` holds the same interface built with [Avalonia](https://avaloniaui.net) instead of WPF. It shares all
card, profile, language and automation code with the WPF app. CI builds it, but releases still ship the WPF app.

```cmd
avalonia\build.cmd
bin\avalonia\OpenAE5.Avalonia.exe
```

Only one of the two apps runs at a time.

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

The layout of the source is described in [CONTRIBUTING.md](CONTRIBUTING.md#how-the-code-is-organised); driver notes are in [docs/DRIVER-NOTES.md](docs/DRIVER-NOTES.md).

## Testing status

# Sound Blaster AE-Series Compatibility Status

| Model | Compatibility status | Testing notes |
|---|---|---|
| **AE-5 Plus** | Tested | Output switching, EQ, SBX effects, Direct Mode (headphones and speakers), profiles, microphone, and Scout Mode tested manually. |
| **AE-5** | Tested | Works the same as AE-5 Plus. |
| **AE-7** | Tested | All implemented functionality tested and working. |
| **AE-9** | Untested | Hardware compatibility not yet verified. |
| **AE-3** | Unverified | Referenced in Creative's 2017 driver package and contemporary reporting. No confirmed commercial release or publicly documented hardware specifications found. |

## AE-3: Historical Notes

The Sound BlasterX AE-3 appeared in Creative driver references shortly after the announcement of the AE-5 in 2017.

Historical reporting from June 2017 identified the following:

- The AE-3 was referenced in Creative's driver package.
- It was reportedly associated with the Sound Core3D DSP.
- No confirmed DAC specifications or detailed hardware configuration were available.
- It was speculated to be a lower-tier product or a potential OEM-oriented variant.

In July 2017, Creative was contacted regarding the AE-3's potential commercial release but declined to comment.

There is currently insufficient evidence to establish whether the AE-3 was:
- A planned retail product that was subsequently cancelled.
- An internal hardware prototype.
- An OEM or derivative product.
- An internal development identifier that never reached production.

**Conclusion:** The AE-3 should not be considered a confirmed commercially released product or a supported device without further hardware evidence.

## Compatibility Classification

OpenAE5 distinguishes between driver-declared compatibility and hardware-verified compatibility.

A device identifier appearing in a driver does not establish that the corresponding physical hardware exists or that OpenAE5 supports it.

- **Tested:** Functionality verified on physical hardware.
- **Untested:** Known commercial hardware, but functionality has not been verified.
- **Unverified:** Hardware existence, specifications, or compatibility remain uncertain.

Historical reference:
- [TousLesDrivers — Sound BlasterX AE-3 driver discovery, June 2017](https://www.touslesdrivers.com/index.php?v_page=3&v_code=6796)
- [TousLesDrivers — Creative contacted about the AE-3, July 2017](https://www.touslesdrivers.com/index.php?v_page=3&v_code=6828)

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

## License

GPL-3.0-or-later (GNU General Public License v3 or any later version) — see [LICENSE](LICENSE).

This is an interoperability project for hardware you own. It contains no Creative code or binaries; the interface was declared from its public COM layout. “Creative”, “Sound Blaster”, and “AE-5” are trademarks of Creative Technology Ltd. This project is not affiliated with or endorsed by Creative.

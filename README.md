<p align="center">
  <img src="assets/icon-256.png" width="96" alt="OpenAE5 icon">
</p>

# OpenAE5

**An open-source Windows control application for Creative Sound BlasterX AE-series sound cards.**

OpenAE5 provides an alternative to Sound Blaster Command. It accesses the card through the COM interface exposed by Creative's driver, so the **Creative driver is required, but Sound Blaster Command is not**.

The project is developed and hardware-tested on the AE-5, AE-5 Plus and AE-7. See [Hardware compatibility](#hardware-compatibility) for the current test status and the distinction between tested hardware and driver-listed models.

Made by [Loki Δ∇Δ (LokiAnomaly)](https://github.com/LokiAnomaly/OpenAE5).

[![License: GPL-3.0-or-later](https://img.shields.io/badge/License-GPL--3.0--or--later-blue.svg)](LICENSE)
![Platform: Windows 10 / 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6)
![Architecture: 32-bit (x86)](https://img.shields.io/badge/arch-x86-555555)

## Hardware compatibility

Compatibility status is based on testing with physical hardware. A model name appearing in a driver package is useful evidence, but it does not by itself establish that OpenAE5 supports that device.

| Model | OpenAE5 status | Testing / evidence |
|---|---|---|
| **Sound BlasterX AE-5 Plus** | **Tested** | Manually tested: output switching, EQ, SBX effects, Direct Mode with headphones and speakers, profiles, microphone processing and Scout Mode. |
| **Sound BlasterX AE-5** | **Tested** | Tested; observed to work the same as the AE-5 Plus. |
| **Sound Blaster AE-7** | **Tested** | All implemented functionality tested and working. |
| **Sound Blaster AE-9** | **Untested** | Commercial model; OpenAE5 compatibility has not been verified. |
| **Sound BlasterX AE-3** | **Driver-listed; untested** | Listed in multiple Creative driver records. No physical card has been tested with OpenAE5; its retail status and exact hardware configuration remain unconfirmed. |

See [CHANGELOG.md](CHANGELOG.md) for release history and compatibility-status changes.

### AE-3: what is known

The Sound BlasterX AE-3 first appeared in reporting about Creative's 2017 driver package, shortly after the AE-5 announcement. At the time, the AE-3 was described as a model referenced by the drivers but not yet announced by Creative. The report suggested it might use the Sound Core3D DSP, but did not provide confirmed specifications for its DAC or the rest of its hardware.

The AE-3 reference was not limited to that first driver discovery. Microsoft's Update Catalog lists the AE-3 in Creative driver packages from both 2017 and 2018, and a later Creative driver archive identifies a package as supporting the Sound BlasterX AE-3/AE-5. These records show that the name persisted in driver distribution metadata; they do not provide a confirmed board-level specification or establish the exact form in which the hardware was made available.

In July 2017, TousLesDrivers asked Creative whether the AE-3 would become a commercial product. Creative declined to comment. The available records therefore establish that the AE-3 was recognised in Creative driver packages, but they do not establish whether it was sold as a standalone retail card, supplied through an OEM, or discontinued before wider release. They also do not establish that OpenAE5 is compatible with it.

References:

- [TousLesDrivers — AE-3 reference discovered in Creative drivers (29 June 2017)](https://www.touslesdrivers.com/index.php?v_code=6753&v_page=3)
- [TousLesDrivers — Creative asked about a possible AE-3 commercial release (28 July 2017)](https://www.touslesdrivers.com/index.php?v_code=6795&v_page=3)
- [TousLesDrivers — Creative Sound BlasterX AE-3/AE-5 driver archive, version 3.2.11.0](https://www.touslesdrivers.com/index.php?v_code=56016&v_page=23)
- [Microsoft Update Catalog — Creative driver package listing Sound BlasterX AE-3 (11 August 2017)](https://www.catalog.update.microsoft.com/ScopedViewInline.aspx?updateid=c878a0bb-6521-4c7b-9099-12bfb545f249)
- [Microsoft Update Catalog — Creative driver package listing Sound BlasterX AE-3 (28 March 2018)](https://www.catalog.update.microsoft.com/ScopedViewInline.aspx?updateid=7398495f-438d-4a51-8221-8270680f71ce)

## Contents

- [Hardware compatibility](#hardware-compatibility)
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
2. Install the [.NET 11 Desktop Runtime, x86](https://dotnet.microsoft.com/download/dotnet/11.0).
3. Download `OpenAE5.exe` from the [latest release](../../releases).
4. Run `OpenAE5.exe`.

OpenAE5 runs in the system tray. Right-click the tray icon to open its menu, or open the settings window.

The release is a single 32-bit executable and requires the x86 .NET Desktop Runtime. It is not code-signed, so Windows SmartScreen may display a warning on first run. Building it yourself with [`build.cmd`](#building-from-source) is an alternative.

## Screenshots

The settings window shown below uses the dark theme with the Windows accent colour. A light theme is also available.

| | |
| --- | --- |
| ![Output page](screenshots/output.png) **Output** — output selection, Direct Mode, Scout Mode, line-out mode, headphone gain and DAC filter. | ![Equalizer page](screenshots/eq.png) **Equalizer** — presets, preamp, ten frequency bands and the curve view. |
| ![Effects page](screenshots/effects.png) **Effects** — Surround, Crystalizer, X-Bass, Smart Volume and Dialog Plus. | ![Microphone page](screenshots/microphone.png) **Microphone** — Noise Reduction, echo cancellation, Smart Volume and Voice Morph. |
| ![Profiles page](screenshots/profiles.png) **Profiles** — saved profiles, startup profile, theme and tray behaviour. | ![Automation page](screenshots/automation.png) **Automation** — a profile per output or running program, and hotkeys. |
| ![Log page](screenshots/log.png) **Log** — timestamped status and error messages for diagnostics. | ![About page](screenshots/about.png) **About** — application version and detected hardware. |

## Features

### Output

- Switch between **Speakers** and **Headphones** from the tray, quick panel or a hotkey.
- Configure line-out mode:
  - Multichannel
  - Stereo / dual headphones
  - Multichannel pseudo 7.1
- Configure headphone gain (low / normal / high, by impedance), DAC filter and whether headphone gain should be remembered.
- Ask for confirmation before switching to high gain.
- **Direct Mode** bypasses the equalizer and DSP effects and applies the direct speaker layout for the current output. The Equalizer, Effects and Microphone pages are disabled while it is active.
- **Scout Mode** enhances quieter sounds, such as footsteps. It is forced off while Direct Mode is active.

### Equalizer and effects

- Ten-band graphic EQ (31 Hz–16 kHz) with preamp. Values are limited to ±12 dB, matching Sound Blaster Command.
- Separate EQ settings for Speakers and Headphones. The page edits the active output's EQ and follows it when the output changes.
- Presets: Flat, Bass boost, Treble boost, Voice clarity, V-shape and Footsteps.
- Curve visualization.
- SBX effects: Surround, Crystalizer, X-Bass, Smart Volume (Normal / Loud / Night) and Dialog Plus.
- **Reset to flat** for EQ and **Reset to defaults** for Effects and Microphone, using the card's own default values.

### Speaker calibration

- Speaker layout: stereo, 2.1, 4.0, 4.1 or 5.1 (changed while Speakers is the output). Not stored in profiles.
- Bass redirection (crossover 10 to 1000 Hz) and subwoofer gain for layouts with a subwoofer.
- Level (-20 to +20 dB) for front, center, subwoofer and rear speakers.
- Distance (0.3 to 2.0 m) for each of them except the subwoofer.
- Disabled while Direct Mode is active.

### Microphone

- Noise Reduction
- Acoustic Echo Cancellation
- Smart Volume
- Voice Morph, with formant, pitch, envelope, quiver and contour parameters

### Profiles and automation

- Named profiles for EQ, effects, microphone, headphone gain and DAC filter.
- Save, load and apply a profile at startup.
- A separate profile for each output, applied when switching between Speakers and Headphones.
- Per-program profiles, applied while the configured program is running. Previous settings are restored when it closes.
- Running programs are checked every two seconds.
- Configurable global hotkeys.
- Optional start with Windows, using the per-user Run key.

### Appearance and localization

- Windows 11 Fluent-inspired interface with Windows accent colour integration.
- Light, dark or follow-Windows theme.
- Sidebar collapses to icons in a narrow window.
- Windows contrast theme and screen reader support.
- English, French, German and Russian translations.
- The application follows the Windows display language by default. A **Language** setting on the Profiles page overrides it. The log remains in English.

Translations are maintained as separate text files. See [Contributing — translation](CONTRIBUTING.md#translating-openae5-no-programming-needed) to add a language without changing code.

## Using OpenAE5

### Reset card

If the sound goes wrong (for example tinny on every channel), **Reset card…** in the tray menu stops the audio services, restarts the card and starts the services again. It needs administrator rights, all audio on the PC stops for a short while, and some programs may need a restart afterwards. It is not guaranteed to help.

### Tray controls

| Action | Result |
|---|---|
| Left-click tray icon | Opens the quick panel (output, Direct Mode, Scout Mode and profiles), or switches output if configured in **Profiles → Tray icon click**. |
| Middle-click tray icon | Switches Speakers ↔ Headphones. |
| Right-click tray icon | Opens the menu: output, Direct Mode, Scout Mode, profiles, reset card, start with Windows, settings and exit. |
| `Ctrl+Alt+F10` (changeable) | Switches Speakers ↔ Headphones. |
| `Ctrl+Alt+F11` (changeable) | Toggles Direct Mode. |

Settings are written to the card immediately as they are changed. **Turn the volume down before switching outputs** because the transition can produce an audible pop.

## Profiles

Profiles are plain-text files stored in `%APPDATA%\OpenAE5\profiles`. They can be inspected, shared or edited manually.

### Stored settings

A profile can store:

- EQ
- SBX effects
- Microphone effects
- Speaker calibration
- Headphone gain
- DAC filter

The card maintains separate EQ settings for Speakers and Headphones. A profile stores the EQ for the output active when it is saved. Saving the same profile while the other output is active adds or updates that output's EQ as well. Loading a profile applies only the EQ for the currently active output.

### Settings not stored in profiles

- Output selection (Speakers / Headphones)
- Line-out mode
- Direct Mode

Loading a profile first turns Direct Mode off so that the profile values can take effect.

### Profile validation

Every profile is verified before settings are written to the card:

- Each line must name a parameter supported by profiles and use the expected type.
- Values must be within their permitted ranges. For example, headphone gain and DAC filter are limited to 0–2; EQ values are limited to ±12 dB.
- NaN and out-of-range values are rejected.
- Files larger than 64 KB or containing more than 200 lines are rejected.

The 0–2 limits for headphone gain and DAC filter are important: higher values can crash Sound Blaster Command.

If any line fails validation, the entire profile is rejected with a reason and nothing is changed on the card. If a load fails part-way through, OpenAE5 rolls back to the previous settings.

The startup profile is recorded in `%APPDATA%\OpenAE5\settings.txt`. Appearance choices, including theme and tray-click behaviour, are stored in `%APPDATA%\OpenAE5\ui.txt`.

## Diagnostics

Two read-only commands help with bug reports and adding support for other cards. Both write diagnostic files to the desktop and do not change a setting.

| Command | What it does |
|---|---|
| `OpenAE5.exe --dump [--redact] [endpoint]` | Writes `OpenAE5-dump.txt`: hardware IDs, audio endpoints, exposed parameters (type, range, default and current value), a feature-capability probe and driver registry settings. `--redact` masks hardware IDs, including GUIDs and device-instance serials. |
| `OpenAE5.exe --watch [endpoint]` | Writes `OpenAE5-watch.txt`, logging changes to effect and microphone parameters while another application (such as Sound Blaster Command) is in use. |

Example:

```cmd
OpenAE5.exe --dump --redact
```

`OpenAE5.exe --debug` additionally logs button presses, tray actions and writes to the card. The log is stored at `%APPDATA%\OpenAE5\app.log` and is also shown on the Log page. If the application is already running, this command enables debugging in that instance.

The log can contain profile and program names; review it before sharing. If the application encounters an unexpected error, it keeps running where possible and appends details to `%APPDATA%\OpenAE5\crash.log`. Attach that file to bug reports when relevant.

`OpenAE5.exe --version` and `OpenAE5.exe --help` display the version and command-line options.

### Selecting an audio endpoint manually

If automatic detection fails, pass the endpoint ID of the card's Speakers output (named `Speakers` on an English Windows installation):

```cmd
OpenAE5.exe --dump "{0.0.0.00000000}.{GUID}"
```

The endpoint ID can also be passed without `--dump` to start the application.

In PowerShell, find the endpoint with:

```powershell
Get-PnpDevice -Class AudioEndpoint -FriendlyName "*Sound Blaster*"
```

The endpoint ID is the portion of `InstanceId` after `SWD\MMDEVAPI\`.

## Building from source

Requirements:

- Windows
- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)

Build with:

```cmd
build.cmd
```

Run the built application with:

```cmd
bin\OpenAE5.exe
```

The first build downloads the 32-bit application host from NuGet.

### Why x86?

The application must be built as `win-x86` because Creative's COM server (`CtxHdC32.dll`) is 32-bit only. The project file sets this target and treats compiler warnings as errors.

To run the application, install the [.NET 11 Desktop Runtime, x86](https://dotnet.microsoft.com/download/dotnet/11.0). The x64 runtime alone is not sufficient. The CPU must support x86-64-v2 (SSE4.2 and POPCNT).


### Tests

Run the profile-validation tests without a sound card:

```cmd
tests\run.cmd
```

## How it works

The Creative driver registers a COM class named `CtHdaMgr` (CLSID `3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3`) implementing `ISoundCore`.

After `BindHardware` binds the interface to an audio endpoint ID, settings are accessed as parameters addressed by feature ID, parameter ID and context through `GetParamValue` and `SetParamValue`.

- `src/Core/Com.cs` declares the COM interface.
- `src/Core/Card.cs` wraps the interface for the application.

<details>
<summary><strong>Parameter reference</strong> — features and parameters mapped so far</summary>

| Feature | Parameter | Meaning |
|---|---|---|
| `0x01000001` Device Control | 15 `SelectOutput` | 1 = Speakers, 0 = Headphones |
| | 0 `LineOutConfig` | 0 = Multichannel, 1 = Stereo / dual headphones, 2 = Multichannel pseudo 7.1 |
| | 16 `HpLoadSelect` (headphone gain) | 0 = Low (16–31 Ω), 1 = Normal (32–149 Ω), 2 = High (150–600 Ω); 3–4 unused |
| | 21 `DacFilterTypeSelect` | 0 = Fast roll-off, 1 = Slow roll-off, 2 = Minimum phase |
| `0x60000001` Efx Master | 2 `ThxMaster` | Master switch for all DSP effects. **Inverted: Direct Mode ON = 0, OFF = 1** |
| | 4 `VipLastState` | Bitmask maintained by the driver for Command's microphone checkboxes: 1 Voice Morph, 2 Noise Reduction, 4 Echo Cancellation, 8 Smart Volume. **Read-only in practice**; writes fail with `E_FAIL`. It follows the Enable values once the microphone master is on. |
| | 5 / 6 | Microphone effects master (enable this before setting an individual microphone effect, as Command does) / Scout Mode master |
| `0x20000004` Noise Reduction, `0x20000010` Mic Smart Volume | 0 / 1 | Enable (bool) / strength (float 0–1) |
| `0x20000008` AEC | 0 / 1 / 2 | Enable / acoustic delay (float ms, 0–11.66) / automatic delay (bool) |
| `0x20000001` Voice FX | 0 | Enable (bool) |
| | 1–3 | Formant 1–3 (float Hz: 200–800, 800–1800, 1600–2750) |
| | 4–8 | Pitch 0.25–4, envelope 0.4–2, pitch variability −1–5, quiver 0–0.2, contour 0–0.4 (floats) |
| `0x10000001` Surround, `0x10000008` Crystalizer, `0x10000020` X-Bass, `0x10000004` Smart Volume, `0x10000002` Dialog Plus | 0 | Enable (bool) |
| | 1 | Strength / level / immersion (float 0–1) |
| X-Bass | 2 | Frequency (float Hz, 10–1000) |
| Smart Volume | 2 | Mode (dword): 0 Normal, 1 Loud, 2 Night |
| `0x10000100` Speaker calibrator | 1–6 | Level: front left, front right, center, subwoofer, rear left, rear right (float dB, −20–20) |
| | 17–19, 21–22 | Delay for the same speakers without the subwoofer (float s): (2.0 − distance in m) / 340 |
| `0x01000002` Processing | 0 / 1 / 2 | Speaker layout: SpeakerConfig (`0x3003` stereo, `0x3F03F` others) / PhysicalSpeakerConfig (3, 11, 51, 59, 63) / SizeSpeakerConfig (3 or 63) |
| `0x10000040` Bass management | 0 / 1 / 6 | Bass redirection (bool) / crossover (float Hz, 10–1000) / subwoofer gain (bool) |
| `0x10000010` Graphic EQ | 0 | Enable (bool) |
| | 1 | Preamp (float dB, −12–12) |
| | 2–11 | Bands 31 Hz–16 kHz (float dB; the card accepts −24–24, while the UI limits values to ±12 like Command) |

`GetParamInfo` and `EnumParams` expose the parameters supported by a card, including type, range and default value. This is how the parameter map above was built. Contributions mapping additional parameters are welcome.

</details>

The source layout is described in [CONTRIBUTING.md](CONTRIBUTING.md#how-the-code-is-organised). Additional driver information is in [docs/DRIVER-NOTES.md](docs/DRIVER-NOTES.md).

## Contributing

The most useful contribution is a report from hardware that has not yet been tested with OpenAE5.

### Testing another card

1. Install Creative's driver for the card. Sound Blaster Command is not required.
2. Run:

   ```cmd
   OpenAE5.exe --dump --redact
   ```

3. Review the generated `OpenAE5-dump.txt` before sharing it. It contains device and driver information, even with hardware identifiers redacted.
4. Attach the dump to a **New card support** issue and identify the exact card model and driver version.

A dump helps establish which parameters the driver exposes. It does not, by itself, verify that every feature works correctly. Functional testing and reports from physical hardware are still needed.

For bug reports, include the card model and Windows version, and attach a redacted `--dump` file when a setting is missing or behaves unexpectedly. See [CONTRIBUTING.md](CONTRIBUTING.md) for parameter mapping, code organization and other ways to contribute.

Please keep the project buildable with `build.cmd` and the .NET 11 SDK.

## Known limitations

- **Speaker calibration:** Side speakers, polarity inversion, center EQ and test tones are not offered.
- **AEC delay settings:** Automatic delay and acoustic delay are not exposed. Writes fail with `E_FAIL` on the AE-5 Plus, so AEC is currently available as an on/off switch only.
- **Headphones via line-out (`HPOutputSelect`):** Has no working effect on the AE-5 Plus and is therefore not exposed.
- **Microphone recording settings:** Recording volume, boost, “Listen to this device” and audio quality are Windows settings, not card parameters, and are outside the current scope.
- **RGB lighting:** Not planned. Use [OpenRGB](https://openrgb.org) for lighting control.

Some behaviour may differ on hardware that has not yet been tested. See [Hardware compatibility](#hardware-compatibility) before assuming that an untested model is supported.

## License

GPL-3.0-or-later (GNU General Public License v3 or any later version). See [LICENSE](LICENSE).

OpenAE5 is an interoperability project for hardware you own. It contains no Creative code or binaries; the COM interface was declared from its publicly exposed layout.

“Creative”, “Sound Blaster” and “AE-5” are trademarks of Creative Technology Ltd. OpenAE5 is an independent project and is not affiliated with or endorsed by Creative Technology Ltd.

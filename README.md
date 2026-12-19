# OpenAE5

A small open-source control app for the **Creative Sound BlasterX AE-5 / AE-5 Plus** on Windows,
as an alternative to Sound Blaster Command. It talks to the card through the same COM interface
the Creative app uses, so it needs Creative's **driver** installed, but not Creative's app.

## Status

| Feature | State |
|---|---|
| Speakers / Headphones switch (tray quick panel, middle-click, Ctrl+Alt+F10) | works on AE-5 Plus (confirmed by hand) |
| 10-band graphic EQ + preamp | implemented, works |
| Headphone gain, DAC filter, line-out mode | implemented; gain and filter names confirmed against Command |
| Direct Mode (master switch + clears effect enables + direct speaker layout for the current output, restored on exit; greys out EQ/Effects/Microphone tabs) | works on headphones; the speakers layout (`0x10003003`) is **not yet tested** |
| SBX effects: Surround, Crystalizer, X-Bass, Smart Volume (Normal / Loud / Night), Dialog Plus | works |
| Direct Mode in the tray menu and Ctrl+Alt+F11 | works |
| Microphone tab: mic effects master, Noise Reduction, Acoustic Echo Cancellation, Smart Volume, Voice Morph | works |
| Other cards (AE-3, AE-7, AE-9) are now matched by name | untested - run `OpenAE5.exe --dump --redact` and send it (the dump includes a feature-capability probe) |

`OpenAE5.exe --watch` is a read-only logger for debugging: it records every change of the effect and microphone parameters while you use Sound Blaster Command, and saves `OpenAE5-watch.txt` on the desktop.
| Remember headphone gain | new; reads and writes the card's own setting, effect not yet checked |
| Headphones via line-out (`HPOutputSelect`, from AE-7 Control) | does not work on the AE-5 Plus, so it is not offered |
| Light / dark / follow-Windows theme, tray quick panel (left-click; can be set back to "switch output" on the Profiles page) | works (theme confirmed by hand) |
| Windows 11 Settings look: left navigation, card rows, toggle switches, your Windows accent colour, Mica title bar on Windows 11 (flat fallback on Windows 10) | new, not yet tested on Windows |
| Profiles (save / load / apply at start; tray submenu) | works |
| "Reset to defaults" on the Effects and Microphone tabs (the card's own default values); "Reset to flat" on the Equalizer tab | works |
| Start with Windows (per-user Run key) | works |
| Single instance (starting the exe again opens the settings window of the running copy) | implemented |
| Scout Mode toggle (tray + Output tab; forced off and greyed out in Direct Mode, restored on exit) | works; unknown whether it changes other parameters |
| Speaker calibrator | not implemented: probed in `--dump` only (feature `0x10000100`, parameters unknown); needs a tester with a multichannel speaker setup, see [CONTRIBUTING](CONTRIBUTING.md) |
| RGB lighting | not planned, use [OpenRGB](https://openrgb.org) |

The echo canceller's "Auto delay" and "Acoustic delay" settings are not offered: writing them fails (E_FAIL) on the AE-5 Plus, so AEC works only as an on/off switch.
Mic recording volume, boost, "Listen to this device" and audio quality are Windows settings, not card parameters, so they are out of scope.

Profiles are plain text files in `%APPDATA%\OpenAE5\profiles`; the startup profile is in `%APPDATA%\OpenAE5\settings.txt`.
Profiles are **verified before anything is written to the card**: every line must name a parameter that profiles store,
have the expected type, and hold an allowed value (for example headphone gain and DAC filter only 0-2, because 3 and above
crash Command; EQ values are clamped to +-12 dB; NaN and out-of-range values are refused; files over 64 KB or 200 lines are
refused). If any line fails, the whole profile is rejected with the reason and **nothing is changed**, so a damaged or
hand-edited file can never leave the card half-configured. Lines from older profiles that set the echo-canceller delay are
ignored.
A profile stores EQ, SBX effects, microphone effects, headphone gain and DAC filter, but not the output or Direct Mode; loading one leaves Direct Mode.

Only tested on an AE-5 Plus. Other models (AE-5, AE-7, AE-9, AE-3) are detected by name but may differ. Reports welcome. See [CHANGELOG.md](CHANGELOG.md) for the per-model testing status and release notes.

## Download

Prebuilt 32-bit `OpenAE5.exe` builds are attached to each [release](../../releases) (built by GitHub Actions
from this source, with a SHA-256 checksum). The exe is not code-signed, so Windows SmartScreen may warn on
first run; building it yourself with `build.cmd` (below) avoids that and takes seconds.

## Build and run

Needs only Windows (the .NET Framework C# compiler that ships with it).

    build.cmd
    bin\OpenAE5.exe

The app **must be 32-bit**: the card's COM server (`CtxHdC32.dll`) is 32-bit only; `build.cmd` handles that.
It finds the card automatically; if it can't, pass the endpoint id:

    bin\OpenAE5.exe "{0.0.0.00000000}.{YOUR-SPEAKERS-ENDPOINT-GUID}"

(In PowerShell: `Get-PnpDevice -FriendlyName "Speakers (Sound BlasterX*"` and take the part of the
InstanceId after `SWD\MMDEVAPI\`.)

## Other cards

Only the AE-5 Plus has been tested. If you have another Creative card, run `OpenAE5.exe --dump` and open a
"New card support" issue with the file it writes; it is read-only and takes a minute. See
[CONTRIBUTING](CONTRIBUTING.md).

## How it works

The Creative driver registers a COM class `CtHdaMgr` (CLSID `3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3`)
implementing `ISoundCore` (IID `6111E7C4-3EA4-47ED-B074-C638875282C4`). After `BindHardware` with the
audio endpoint id, every setting is a *parameter* addressed by (feature id, param id, context):
`GetParamValue` / `SetParamValue`. `src/Com.cs` declares the interface; `src/Card.cs` wraps it.

Parameters used so far:

| Feature | Param | Meaning |
|---|---|---|
| `0x01000001` Device Control | 15 `SelectOutput` | 1 = Speakers, 0 = Headphones |
| | 0 `LineOutConfig` | 0 Multichannel, 1 Stereo/dual HP, 2 Multichannel pseudo 7.1 |
| | 16 `HPLoadSelect` (headphone gain) | 0 Low (16-31 ohm), 1 Normal (32-149 ohm), 2 High (150-600 ohm); 3-4 unused |
| | 21 `DACFilterTypeSelect` | 0 Fast roll-off, 1 Slow roll-off, 2 Minimum phase |
| `0x60000001` Efx Master | 2 `THXEfx Master OnOff` | master switch for all DSP effects. **Inverted: Direct Mode ON = 0**, OFF = 1 |
| | 5 / 6 | mic effects master / Scout Mode master |
| `0x20000004` Noise Reduction, `0x20000010` Mic Smart Volume | 0 / 1 | enable (bool) / strength (float 0..1) |
| `0x20000008` AEC | 0 / 1 / 2 | enable / acoustic delay (float ms, 0..11.66) / auto delay (bool) |
| `0x20000001` Voice FX | 0 | enable (bool) |
| | 1-3 | formant 1-3 (float Hz: 200..800, 800..1800, 1600..2750) |
| | 4-8 | pitch 0.25..4, envelope 0.4..2, pitch variability -1..5, quiver 0..0.2, contour 0..0.4 (floats) |
| `0x10000001` Surround, `0x10000008` Crystalizer, `0x10000020` X-Bass, `0x10000004` Smart Volume, `0x10000002` Dialog Plus | 0 | enable (bool) |
| | 1 | strength / level / immersion, float 0..1 |
| X-Bass | 2 | frequency, float Hz, 10..1000 |
| Smart Volume | 2 | mode, dword: 0 Normal, 1 Loud, 2 Night |
| `0x10000010` Graphic EQ | 0 | enable (bool) |
| | 1 | preamp, float dB, -12..12 |
| | 2..11 | bands 31 Hz..16 kHz, float dB (card accepts -24..24; the UI limits to +-12 like Command) |

`GetParamInfo` / `EnumParams` list everything a card supports (type, range, default), which is how
the above was found. Contributions that map more parameters are very welcome.

## Notes

- Reverse-engineering notes on the Creative driver package (hardware ids, file layout, firmware container format) are in [docs/DRIVER-NOTES.md](docs/DRIVER-NOTES.md).
- Interoperability project for hardware you own. It contains no Creative code or binaries; the
  interface was declared from its public COM layout. "Creative", "Sound Blaster" and "AE-5" are
  trademarks of Creative Technology Ltd; this project is not affiliated with or endorsed by Creative.
- Settings changes go straight to the card. Whether they survive a reboot without Creative's software
  running is not yet known.
- Turn the volume down when testing: switching outputs can pop.

## License

GPL-3.0-or-later (GNU General Public License v3 or any later version), see LICENSE.

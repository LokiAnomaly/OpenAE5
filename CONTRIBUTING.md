# Contributing

OpenAE5 was written against one card, an **AE-5 Plus**. Other Creative cards that use the same driver
interface (`ISoundCore`) may work, but may also expose different settings. The easiest, most valuable
contribution is a report from a card we haven't seen.

## Adding another card (no programming needed)

1. Build or download OpenAE5 (see the README) and make sure Creative's **driver** is installed.
2. Run it with `--dump` from a command prompt or PowerShell in the folder with the exe:

       OpenAE5.exe --dump

   It writes `OpenAE5-dump.txt` to your desktop and shows where. The dump is **read-only**: it never
   changes a setting. It contains your Creative hardware ids, the names of your active audio outputs,
   and every parameter the card exposes with its type, range, default and current value. It also shows the
   raw contents of variable-size parameters (names of options, jack information, firmware string), every
   context the card reports, parameter ids the card answers to but does not list (marked `PROBE`), and a
   copy of Creative's driver settings from the registry (the `Creative Tech` keys in HKLM and HKCU).
3. If it says it could not find your card, copy the id of your card's speaker output (named in your Windows language) from the
   dump's endpoint list and run `OpenAE5.exe --dump "{0.0.0.00000000}.{GUID}"`.
4. Open an issue with the **New card support** template and attach the file. Check the file first: it
   lists device names, the Windows version and Creative's driver settings. Registry values can contain
   file paths, so look for your user name and remove it if you prefer. It's your call what you share.

### Mapping what each setting does (optional, very helpful)

A name like `HPLoadSelect` doesn't tell us what each number means. To find out:

1. In Creative's Sound Blaster Command, set the option you're curious about to value A. Run
   `OpenAE5.exe --dump` and rename the desktop file to `A.txt`.
2. Change **only that option** in Command to value B, run `--dump` again, rename it to `B.txt`.
3. In PowerShell: `Compare-Object (Get-Content A.txt) (Get-Content B.txt)`.
   Lines that differ show which parameter moved and what value each choice sets. Ignore time stamps
   and anything that changes by itself (for example jack status).
4. Add what you found to the issue: "parameter X, value 0 = ..., value 1 = ...".

Warning: values outside the range a setting really supports can misbehave. For example, on the AE-5 Plus,
headphone-gain values 3 and 4 do nothing and crash Command. Please map settings only through
Command's own UI, as above, and don't write values by hand.

## Translating OpenAE5 (no programming needed)

All interface text is in `lang/`, one file per language. `lang/en.lang` is the reference.
You can send a pull request, or open an issue with the **Translation** template and attach your file
(renamed to `.lang.txt` or zipped). The same template takes corrections and requests for a language.

### Adding a language

1. Copy `lang/en.lang` and name the copy after the language code: `fr.lang`, `pl.lang`, `pt-BR.lang`.
2. Set `language.name` to the language's own name (it is what the language list shows).
3. Translate the text after each `=`. Keep the keys, and keep `{0}`, `{1}` where English has them. `\n` is a line
   break. Save as UTF-8.
4. To try it without building, put the file in a folder called `lang` next to `OpenAE5.exe` and restart the app.
5. Run `build.cmd`. It checks every file and embeds it in the exe.

### Updating an existing language

1. Edit the file in `lang/`, for example `lang/de.lang`. Change only the text after `=`.
2. To find texts that are not translated yet, run `build.cmd`: it lists the missing keys for each language.
   Copy those lines from `en.lang` and translate them.
3. Try and check it as above. For a small correction you don't need the file: name the key or the current text
   in a **Translation** issue and give the better wording.

### What the build checks

The build **stops** on a broken line, an unknown or repeated key, wrong placeholders, a missing `language.name`,
a file that is not UTF-8, or code that asks for a key `en.lang` lacks. A text you have **not translated** is only a
warning; the app shows the English one.

Please look at every page afterwards: a text that is much longer than the English can be cut off. The log and the
`--dump` / `--watch` reports stay in English on purpose, so that bug reports can be read by the maintainers.

## How the code is organised

| File | Role |
|---|---|
| `lang/*.lang` | All interface text. Code names a key (`L.T("nav.output")`), never the wording. |
| `src/Core/Lang.cs`, `tools/LangCheck.cs` | Loading translations, and the build step that checks them. |
| `src/Core/Com.cs` | COM declarations for `ISoundCore`, parameter and feature ids. Layout must match the driver exactly. |
| `src/Core/Card.cs` | One bound connection, typed get/set helpers, Direct Mode, endpoint discovery. |
| `src/Core/Session.cs`, `src/Core/CardState.cs` | The card thread. Windows never call `Card` directly: they post work with `Session` and redraw from `CardState`. |
| `src/UI/MainWindow*.cs` | The settings window (Avalonia). Each control is bound to one (feature, parameter). |
| `src/Core/Automation.cs`, `src/Core/AutoEngine.cs` | Automatic profiles per output and per program. |
| `src/UI/EqCurve.cs`, `src/UI/HotkeyBox.cs` | Equalizer curve and hotkey box. |
| `src/Core/Profiles.cs` | Profiles, startup profile, start with Windows. |
| `src/UI/App.cs`, `src/UI/Ui.cs`, `src/UI/Backdrop.cs` | Theme colours, shared controls, and Mica. |
| `src/Core/Hotkey.cs`, `src/Core/EqPresets.cs`, `src/Core/AppLog.cs`, `src/Core/AppSettings.cs` | Hotkeys, presets, persistent log, interface choices. |
| `src/Core/Hardware.cs` | Which card and driver are installed (About page, log). |
| `src/UI/Program.cs`, `src/UI/TrayController.cs`, `src/Core/GlobalKeys.cs` | Single instance, tray icon and menu, hotkeys. |
| `src/UI/QuickPanel.cs` | Tray flyout (output, Direct, Scout, profiles); no card logic, only delegates into `TrayController`. |
| `src/Core/EndpointState.cs`, `src/Core/EndpointWatcher.cs` | Follows outputs being enabled or disabled while the app runs. |
| `src/Core/`, `src/UI/` | Card, profile and automation logic; windows and tray. The tests compile a listed set of `Core` files. |
| `src/Core/Diagnostics.cs` | The `--dump` and `--watch` reports. |
| `assets/`, `tools/make-icon.py` | App icon (`OpenAE5.ico`) and the script that generates it (Pillow). The icon is embedded by `build.cmd`. |
| `src/Core/Hda.cs` | Reads the driver package and firmware files for `--dump`; see `docs/DRIVER-NOTES.md`. |

To support a new model once its dump is mapped: add its ids to `Com.cs`, show or hide controls by
which parameters its dump contains, and add its model name to `Card.Models` so that
`Card.FindEndpoint` recognises its speaker output. The app targets .NET 11 (`OpenAE5.csproj`, 32-bit); warnings are errors.

## Help wanted: speaker calibrator

The card exposes a "Speaker Calibrator" feature (`0x10000100`) that nobody has been able to test:
per-speaker level (-20..20 dB), delay (0..0.02 s, which is up to about 6.9 m of path difference),
polarity invert and a "Center EQ" switch, for FL, FR, FC, LFE, RL, RR, SL, SR. Everything is 0 / off by
default, which means no effect. It is meant for balancing a multichannel speaker setup: trim the level
of each speaker and delay the near ones so sound from all speakers arrives together.

It is not implemented because it needs someone with a multichannel setup (or at least stereo speakers
at unequal distances) who can check that each control does what it says. If that's you, open an issue
and we'll add a tab for it.

## Tests

`tests\run.cmd` builds and runs the profile-verification tests (no sound card needed; GitHub Actions runs them on
every push). If you add a parameter to profiles, add it to the allow-list in `src/Core/Profiles.cs` and add a test for its limits.

## Reporting bugs

Use the bug template. Include your card model, Windows version, what you did and what you expected.
For anything that involves a wrong or missing setting, attach a `--dump` file as well.

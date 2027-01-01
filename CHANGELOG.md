# Changelog

All notable changes to OpenAE5. Testing status is per model: only the **AE-5 Plus** has been
tested on hardware; other models are detected by name and their feature support is probed by
`--dump` (see below), not verified by hand.

## Unreleased

- "Reset card" in the tray menu restarts the audio services and the card, for when the sound goes wrong. It asks for
  administrator rights.
- Speaker calibration: level (-20 to +20 dB) and distance (0.3 to 2.0 m) per speaker, on a new Calibration page.
  Profiles store it. Test tones and feet are not included.
- Fix: X-Bass is available on speakers with the stereo layout, as in Sound Blaster Command.
- Speaker layout selection (stereo, 2.1, 4.0, 4.1, 5.1) on the Calibration page, which lists only those speakers.
- Bass redirection, crossover frequency and subwoofer gain for layouts with a subwoofer. Profiles store them.

## 1.3.0 (31.12.2026)

- French translation.
- The Effects page has an SBX Profile switch that turns effect processing off or on without using Direct Mode, with English, German and Russian text.
- The page buttons (such as "Reset to defaults") now follow the page content instead of sitting at the bottom of the window.
- Outputs enabled or disabled in Windows are picked up while the app runs: after enabling Speakers, the analog settings become available without a restart.
- An Avalonia version of the interface.
- Fix: Direct Mode is read from the speaker layout's Direct flag, not from the effects master switch, so having processing switched off no longer shows as Direct Mode.
- Fix: leaving Direct Mode puts the effects master back as it was instead of always switching it on.
- Direct Mode is refused, with a message, if the card lists no Direct layout for the output.
- With only S/PDIF active the app now starts, with the analog output settings other than line-out mode disabled. A disabled Speakers output gets its own message.
- Releases ship the Avalonia app, as `OpenAE5.exe`. The WPF app has been removed; the sources are in `src/Core` and `src/UI`.
- The About page can check GitHub for a newer release.
- The About page shows the licence and third-party notices.


## 1.2.0 (26.12.2026)

### Changed
- Message and question boxes now follow the app theme.
- Fix: the tray menu shows ticks again for the output, Direct Mode, Scout Mode and Start with Windows.
- Fix: the taskbar could cover part of the tray menu.
- The hotkey settings have a "Reset to default" button.
- The status line at the bottom of the settings window is hidden; a switch on the Profiles page shows it.
- Loading with no profile selected now asks you to select one, instead of "Profile not found".
- Lower memory use: the windows are drawn in software, the background GC is off, and idle memory is
  handed back to Windows a few seconds after the last window closes.
- The interface is now WPF with the Windows 11 Fluent theme, replacing the WinForms windows.
- The sidebar folds to icons when the window is narrow.
- The tray quick panel uses Mica and rounded corners (Windows 11 22H2 or later), with toggle switches.
- The `dpi=off` and `mica=off` lines in `ui.txt` no longer do anything.
- `--debug` logs fewer interface actions: button presses and the tray, not every control.
- Runs on .NET 11 instead of .NET Framework 4.8. **You now need the .NET 11 Desktop Runtime (x86).** The CPU must support x86-64-v2.
- Building needs the .NET 11 SDK; the Windows-bundled C# compiler is no longer supported.

## 1.1.0 (23.12.2026)

- Fix: the log and the program list and name box stayed dark after switching to the light theme on another page.
- Text boxes and lists are now translucent like the rest of the window. A text box turns solid while you type in it.
  The log selects whole lines (drag, Ctrl+A, Ctrl+C) rather than single characters.
- **Mica across the settings window** (Windows 11 22H2 or later): navigation, header and page background now show
  the backdrop, and the cards are a light wash over it. Drop-down lists use Acrylic. Earlier versions only had it on the title bar. `mica=off` in `ui.txt` turns it off.
  Not yet checked on real Windows.
- **AE-7 and non-English Windows:** the speaker output is now found by model name and connector type,
  no longer by the English name "Speakers" (reported from an AE-7 on a Polish system, where it is "Głośniki").
  An AE-7 owner reports the card recognised and the features working.
  The new detection also works on an AE-5 Plus.
- Fix: `--dump --redact` left Windows audio device ids inside the card's raw values.
- Fix: `--dump --redact` removed the card's whole hardware id instead of only the instance serial.
- Fix: `--dump` looked for the driver package in `Windows\DriverStore` instead of `Windows\System32\DriverStore`.

- **Translations:** all interface text lives in `lang\*.lang`, checked and embedded by `build.cmd`. German is included.
  A language setting appears on the Profiles page when a translation is available. The log stays in English.

- **Card access moved to its own thread.** A busy or refusing driver no longer freezes the windows, and every control
  is redrawn from what the card reports afterwards.
- **Automatic profiles:** one per output, and one per running program (your previous settings come back when it closes).
- **Equalizer presets** (Flat, Bass boost, Treble boost, Voice clarity, V-shape, Footsteps) and a curve view.
- **The equalizer is laid out horizontally:** bands side by side from low to high, each with an upright slider.
- **Hotkeys can be changed** or removed.
- **Confirmation before high headphone gain.**
- **The log is kept** in `%APPDATA%\OpenAE5\app.log`, including errors from the tray and hotkeys.
- **Windows 11 look:** auto-hiding scroll bars, 4 px card corners, larger body and title text, rounded tray menu,
  name box and list selection with an accent bar, solid focus rings, short animations, contrast theme support.
- Less flicker: cards and pages are double-buffered, and a refresh no longer blinks greyed-out controls.
- **Detected hardware** (card, PCI ids, driver version) on the About page and in the log.
- **`--debug`** logs every action and every write to the card.
- Log lines say whether a setting is for playback (and which output) or the microphone.
- **Screen readers:** sliders, drop-downs, switches and navigation report their names and values.
- Fixes: the Smart Volume mode box was missing; Reset to defaults in Loud / Night mode; a failed profile load now returns to Direct Mode; profiles with
  brackets in the file name load; a refused write no longer leaves a control showing the wrong value; clicking an
  open drop-down closes it.

## 1.0.1 (2026-12-21)

Bug-fix and polish release after a full code review.

- **Equalizer is per output.** The card keeps a separate EQ for Speakers and for Headphones (Sound Blaster Command
  shows one curve for each), and OpenAE5 ignored that:
  - The settings window did not re-read the sliders after an output switch from the tray, the hotkey or the quick
    panel, so it kept showing the other output's EQ. It now re-reads after every output switch, including its own
    Speakers / Headphones buttons. Changing the output never writes one output's EQ onto the other.
    The driver swaps the EQ a moment after the switch returns, so the window keeps polling the card for a few
    seconds after a switch and updates the sliders as soon as the card's values change.
  - The Equalizer page says which output it is editing, and "Reset to flat" says which one it reset.
  - Profiles tag their EQ lines with the output they were read from (`o0` headphones, `o1` speakers) and load only
    the lines for the output that is active. Saving on one output keeps the other output's EQ already in the profile.
    A profile with no EQ for the active output leaves the EQ alone and says so. Profiles saved by 1.0.0 have no tag
    and still apply their EQ to whichever output is active. Profiles saved by this version cannot be read by 1.0.0.
  - Known limit: a profile only holds the EQ of an output you have saved on, because reading the other output's EQ
    would mean switching outputs. Effects and microphone settings are still stored once per profile.
- **At least one Acoustic Engine effect stays on**, like Sound Blaster Command: the switch of the last effect that is
  on (Surround, Crystalizer, Bass, Smart Volume, Dialog+) is greyed out, so switching them all off can no longer flip
  the card into Direct Mode. Bass does not count while it is unavailable (speakers).
- **Smart Volume Strength** is greyed out in Loud and Night mode: the card only accepts it in Normal mode and answered
  "access denied" (the log showed "Strength write failed"). Profile loads set the mode before the strength and drop
  the strength when the saved mode is not Normal, instead of failing the whole profile and rolling it back.
- Fixes: holding the hotkey no longer auto-repeats (the output used to flip back and forth while
  Ctrl+Alt+F10 / F11 was held, which pops); the "hotkey already taken" balloon names the right key
  when both are taken; a profile named like a Windows device (`con`, `nul`, `com1`...) can be saved
  (it gets an underscore); a deleted or renamed startup profile is reported at once instead of being
  retried five times; the settings window now recovers if the card was not ready at the first read
  (it used to stay stale until reopened); unknown command-line options are reported instead of being
  taken as an endpoint id; an unreadable registry key while looking for the card is "no card found",
  not a crash.
- **Sharp at any display scale:** the app is now DPI-aware, so the settings window, quick panel and
  dialogs are drawn at the real resolution instead of being stretched by Windows (the blur at 125% and
  up). The layout now actually scales (the old `AutoScaleMode.Dpi` never did; windows are now scaled
  explicitly once they are built), the toggle/radio glyphs scale, card dividers follow the real row heights, and on a small screen
  the settings window shrinks to the usable area (its pages scroll). If a display setup misbehaves, put
  `dpi=off` in `%APPDATA%\OpenAE5\ui.txt` to get the old behaviour back. Known limit: after dragging the
  window to a monitor with a different scale it is stretched by Windows until the app is restarted there.
- **Windows 11 Settings look, finished:** the page stacks no longer use the native scroll bar (its track drew a
  black background in the dark theme); a thin overlay thumb scrolls them instead, with the page colour showing
  through the track, and the cards keep the same width whether the thumb is showing or not. Card separator
  lines are drawn as their own 2 px rows in the page colour, only under rows that have more below them;
  toggle knobs use the dark inner dot Windows draws in dark themes; the title bar repaints at once on a
  theme change instead of lagging until the next focus change; drop-downs and radio/toggle placement match
  the Windows 11 Settings rows.
- Polish: saving over an existing profile asks first; Enter on the delete confirmation now means
  "No"; unexpected UI errors are written to `%APPDATA%\OpenAE5\crash.log` and the app keeps running
  instead of showing the .NET crash dialog; `--version` and `--help`; the settings window is closed
  cleanly on Exit; the log trims on a line boundary.
- **X-Bass on speakers:** the card answers "access denied" for X-Bass on speakers, but the app did not recognise
  that error (the runtime reports it as `UnauthorizedAccessException`, not `COMException`). Direct Mode failed with
  "clearing X-Bass", the log said "could not read: Access is denied", and the effect was never greyed out. Denials
  are now recognised everywhere, the Bass controls are greyed out while the output is Speakers (like Sound Blaster
  Command), and profiles save and load on speakers without X-Bass instead of failing or rolling back.
- New **About** page in the settings window (version, author and GitHub link, moved off the
  Profiles page); the README now has a screenshots gallery and an About section.
- Build: `build.cmd` / `tests\run.cmd` prefer the Roslyn C# compiler from Visual Studio /
  VS Build Tools (`/langversion:latest`, still x86, still warnings as errors) and fall back
  to the C# compiler that ships with Windows. See `docs/NET-MIGRATION.md` for the
  modern-.NET and language-move assessment.
- Fixes from the release audit: a drop-down that the card refuses now shows the card's real value
  again instead of keeping the unapplied choice; the tray tooltip no longer claims Headphones for an
  unknown output value; `--watch` releases its old connection when it reconnects; a thumb drag in a
  page stack no longer ends if the pointer leaves the thumb.
- More fixes from the review: a cached "access denied" no longer looks like a different error to callers that defer
  denied features; the microphone state check now includes the Voice Morph bit; the tray and
  quick panel no longer claim Headphones for an unknown output value; the "Remember headphone
  gain" switch is re-enabled on the next successful read; `ui.txt` is written atomically;
  `--dump` releases its COM connection and tolerates one bad endpoint entry.
- Tests: 119 checks (new ones for the EQ output tags, merging on save and filtering on load, device-name
  handling, denied errors, saving on speakers, and the Smart Volume mode-before-strength ordering).

## 1.0.0 (2026-12-20) - first release

OpenAE5 replaces Sound Blaster Command for the everyday settings of the AE-5 / AE-5 Plus: output
switch, Direct and Scout Mode, equalizer, SBX effects, microphone effects, headphone gain, DAC
filter, profiles, start with Windows. It talks to Creative's driver directly, so only the driver is
needed.

### Microphone
- Ticking a microphone effect now does what Command does: the microphone master is switched on first,
  then the effect's Enable, so Command shows the same ticks after you reopen it. (Writing the driver's
  bitmask directly is refused with `E_FAIL`; the driver keeps it itself.)
- The driver turns Noise Reduction on by itself when Echo Cancellation is ticked; OpenAE5 puts any effect
  that was off back and re-reads all switches after every click, so they always show the card's real state.
- The master switch follows the effects automatically (the separate "Microphone effects" switch is gone);
  profile loads and "Reset to defaults" rebuild it.

### Windows 11 Settings look
- Left navigation with icons (Segoe Fluent Icons, or Segoe MDL2 Assets on Windows 10) and the page title on top.
  Settings are grouped on rounded cards with title, description and the control on the right.
- Toggle switches, rounded buttons and drop-downs, WinUI-style slider thumb.
- The accent colour is read from Windows (`Explorer\Accent\AccentPalette`, the light shade on dark and the
  dark shade on light backgrounds, like Windows 11; DWM and default-blue fallbacks) and follows changes live.
- Segoe UI Variable text on Windows 11, Segoe UI on Windows 10. Mica title bar on Windows 11 (build 22000+);
  on Windows 10 the title bar is the plain dark or light one. The window body is a solid colour on both.
- Light, dark or follow-Windows theme; tray quick panel (left-click the tray icon).
- A Log page replaces the bottom status bar (timestamps, Copy log, Clear). A dot on its navigation entry shows
  when a new error was logged. The first log line is the app version.

### Fixes since the first public drafts
- "Headphones" radio label was clipped on the Output page; the row now reserves the measured width of both radios.
- `Theme.Px` re-reads the DPI scale (at most once a second) so owner-drawn controls stay correct after a monitor change.
- Tray "Scout Mode" toggle no longer calls `Card.GetDirectMode()` outside its try/catch.
- Direct Mode on Speakers no longer fails with "Access is denied": X-Bass is refused by the card on Speakers
  (Command greys it out too), so it is skipped, greyed out and listed in the log instead of aborting.

### Reliability
- Thread-safe card access: all COM calls run under one lock, `--watch` uses its own connection.
- Atomic persistence for Direct Mode state and profiles (temp file + replace), with validation and rollback on load.
- Single-instance handling no longer blocks on a stale mutex.
- Sliders write to the card on release/key press, not on every drag step; EQ reset writes each band once.
- Profile loads cache card ranges and retry transient access-denied errors consistently.

### Build, tests, diagnostics
- Versioned build (`AssemblyInfo`) with debug symbols and warnings as errors; 88 checks run by `tests\run.cmd`.
- GitHub Actions builds, tests and packages on every push; pushing a `v*` tag publishes the release.
- `--dump [--redact]` writes a full parameter report (with a feature-capability probe); `--watch` logs what
  another app writes to the card. Speaker Calibrator (`0x10000100`) is probed only, not implemented.

### Tested status by model

| Model | Status |
|---|---|
| AE-5 Plus | Tested by hand: output switch, EQ, SBX effects, Direct Mode (headphones and speakers, including the speakers layout `0x10003003`), profiles, microphone tab, Scout Mode. Settings survive a reboot without Sound Blaster Command running. |
| AE-5 | Matched by name only; untested. Run `--dump --redact` and send it. |
| AE-7, AE-9, AE-3 | Matched by name only; untested. Run `--dump --redact` and send it. |

Not verified or not offered on the AE-5 Plus: the "Remember headphone gain" switch (reads and writes
work, no audible effect observed), AEC acoustic/auto delay (writes fail with `E_FAIL`, so AEC is
on/off only), headphone output via line-out (`HPOutputSelect`, no effect).

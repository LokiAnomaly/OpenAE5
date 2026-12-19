# Changelog

All notable changes to OpenAE5. Testing status is per model: only the **AE-5 Plus** has been
tested on hardware; other models are detected by name and their feature support is probed by
`--dump` (see below), not verified by hand.

## 1.1.0 (unreleased)

### Fixes
- Output tab: "Headphones" radio label was clipped ("Headphon...") because the fixed 260px column + AutoSize
  FlowLayoutPanel squeezed the last radio below its measured width. The Output row now reserves the measured
  width of both radios and the panel fills its cell, so neither label can be clipped.
- `Theme.Px` no longer caches the first monitor's DPI scale; it is read fresh, so owner-drawn controls stay
  correct after a monitor/DPI change.
- Tray "Scout Mode" toggle no longer calls `Card.GetDirectMode()` outside its try/catch.

### Windows 11 Settings look
- Left navigation with icons (Segoe Fluent Icons, or Segoe MDL2 Assets on Windows 10) and the page title on top,
  instead of tabs. Settings are grouped on rounded cards with title, description and the control on the right.
- Toggle switches replace check boxes; rounded buttons and drop-downs; WinUI-style slider thumb.
- The accent colour is read from Windows (`Explorer\Accent\AccentPalette`, light and dark shade like Windows 11
  uses, with DWM and default-blue fallbacks) and follows changes while the app runs.
- Status messages moved from the bottom bar to a Log page (timestamps, Copy log, Clear). A dot on its navigation
  entry shows when a new error was logged.
- Segoe UI Variable text on Windows 11, Segoe UI on Windows 10. Mica title bar on Windows 11 (build 22000+);
  on Windows 10 the title bar is the plain dark or light one. The window body is a solid colour on both.

### Reliability (P0)
- Thread-safe card access: all COM calls run under one lock, `--watch` uses its own connection.
- Atomic persistence for Direct Mode state and profiles (temp file + replace), with validation
  and rollback on load.
- Single-instance handling no longer blocks on a stale mutex.

### Performance and UI (P1)
- Sliders write to the card on release/key press, not on every drag step; EQ reset writes each
  band once.
- Profile loads cache card ranges (one `GetParamInfo` per parameter) and retry transient
  access-denied errors consistently.
- Effects and Microphone tabs are built from descriptor tables; DPI scaling and Home/End tab
  navigation; wait cursor while reading the card.

### Build, tests, privacy (P2)
- Versioned build (`AssemblyInfo`, version 1.1.0) with debug symbols and warnings as errors.
- Tests call internals directly via `InternalsVisibleTo` instead of reflection; added Save
  round-trip, `CleanName`, `IsDenied` and `HdaFile.Parse` tests (88 checks, no sound card needed).
- `--dump --redact` masks hardware ids (GUIDs and device-instance serials) in the report.
- `--dump` now includes a feature-capability probe (`GetParamInfo` on each feature), so other
  models can report which features their firmware actually exposes. Speaker Calibrator
  (`0x10000100`) is probed only; it is still **not implemented** (parameters unknown, no
  multichannel test setup).

### Tested status by model

| Model | Status |
|---|---|
| AE-5 Plus | Tested by hand: output switch, EQ, SBX effects, Direct Mode (headphones and speakers, including the speakers layout `0x10003003`), profiles, microphone tab, Scout Mode. Settings survive a reboot without Sound Blaster Command running. |
| AE-5 | Matched by name only; untested. Run `--dump --redact` and send it. |
| AE-7, AE-9, AE-3 | Matched by name only; untested. Run `--dump --redact` and send it. |

Known untested on the AE-5 Plus as well: theme/quick-panel changes, remember-gain effect,
AEC acoustic/auto delay (writes fail with E_FAIL, so AEC is on/off only).

# Changelog

All notable changes to OpenAE5. Testing status is per model: only the **AE-5 Plus** has been
tested on hardware; other models are detected by name and their feature support is probed by
`--dump` (see below), not verified by hand.

## 1.1.0 (unreleased)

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
| AE-5 Plus | Tested by hand: output switch, EQ, SBX effects, Direct Mode (headphones), profiles, microphone tab, Scout Mode. Speakers Direct Mode layout (`0x10003003`) not yet tested. |
| AE-5 | Matched by name only; untested. Run `--dump --redact` and send it. |
| AE-7, AE-9, AE-3 | Matched by name only; untested. Run `--dump --redact` and send it. |

Known untested on the AE-5 Plus as well: theme/quick-panel changes, remember-gain effect,
AEC acoustic/auto delay (writes fail with E_FAIL, so AEC is on/off only).

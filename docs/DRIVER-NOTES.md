# Driver notes — Creative HDA (CA0132) stack, AE-5 / AE-5 Plus

Everything below was reverse-engineered from the Creative driver package
(`ctxhda.inf_amd64_*`, driver versions 6.0.105.55 and 6.0.105.65) as shipped with
SB Command 3.5.10 on Windows 10 x64, cross-checked against a live AE-5 Plus dump
and the DriverStore export. Verified facts are marked; open questions are in §10.

## 1. Hardware ids (from ctxhda.inf)

Class: `Media` ("Sound, video and game controllers"), provider *Creative Technology Ltd.*

| Device id | Subsys | Product |
|---|---|---|
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00511102` | Sound BlasterX AE-5 |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00611102` | Sound BlasterX AE-3 |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00711102` | AE-9 |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00721102` | AE-9 DB (Dolby) |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00731102` | AE-9 PE (Pro) |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00741102` | AE-9 PE DB |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_00811102` | AE-7 |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0011` | `SUBSYS_01911102` | **AE-5 Plus** |
| `HDAUDIO\FUNC_01&VEN_1102&DEV_0013` / `DEV_0015` | — | extra install-list variants; `DEV_0015` appears only in the 105.65 INF |

`DEV_0015` + `SUBSYS_0191` is what a fresh AE-5 Plus install binds to; older cards
bind via `DEV_0011`.

## 2. The two driver packages (DriverStore)

| | `ctxhda_6.0.105.55` (orphan) | `Sound Blaster Audio Controller_6.0.105.65` (active) |
|---|---|---|
| INF `DriverVer` | `09/07/2020, 6.0.105.0055` | `11/24/2022, 6.0.105.0065` |
| DriverStore folder (hash) | `ctxhda.inf_amd64_1239ba03e9051498` | `ctxhda.inf_amd64_f05837e20abd2faf` |
| Status | "Drivers without existing device" — leftover from an older SB Command | bound; CoInstaller `SourcePath` points here |
| `AMD64\CtxHda.sys` | 1,210,704 B  <br> MD5 `0ed13c09bbc4a4416051d5101656f6ed` | 1,227,280 B  <br> MD5 `386dc6a96a0bcf6b1d2f47a5ca597ef6` |
| `AMD64\CtxHdb.sys` | 52,048 B | 64,056 B |
| `CtxRFX64.hda` | 18,927 B — **identical in both** | 18,927 B |
| `CtxMLX64.hda` | 8,919 B — **identical in both** | 8,919 B |
| `CtxHda64.cat` | 67,042 B | 92,019 B |

Firmware-file fingerprints (identical in every location on the machine):

| File | Size | MD5 | SHA-256 |
|---|---|---|---|
| `CtxRFX64.hda` | 18,927 | `a7129b0291d0575c50b1a02bc33933ff` | `568e52b35c24092bd763ffd929a1a0ee21a3722649e69ed9acd2f05400fdbda9` |
| `CtxMLX64.hda` | 8,919 | `b454ecdf6013f7c90e40870264b372f1` | `50af6364b27f48003b2280a0e56e1dfdbed766f488702bda79232112051ee1be` |

`CtxHda.sys` SHA-256: 105.55 `9273eb1c…c730f201`, 105.65 `4be35390…79dccf` (full
values also baked into `src/Core/Hda.cs → DriverInfo.Known`).

Package layout (both): `AMD64\` with `CtxHda.sys`, `CtxHdb.sys`, `CtxAs64.dll`,
`CtxDco64.dll`, `CtxDsd64.dll`, `CtxHdC64.dll`, `CtxMLX64.dll`, `CtxRFX64.dll`,
`CtxSvc64.exe` (+32-bit twins for WOW); root: `CtxHda.ini`, `CtxHda64.cat`,
`CtxMLX64.hda`, `CtxRFX64.hda`, `ctxhda.inf`, `ctxhda.PNF`. The INF copies the two
`.hda` files via `AddMCat.exe` catalog-add steps (tag `16425`).

## 3. Stack component map

| Component | Role | Evidence |
|---|---|---|
| `CtxHda.sys` | HDA minport driver; **embeds the card DSP firmware** (see §6) | disassembly; rdata blobs |
| `CtxHdb.sys` | companion bus/filter driver | small, few exports |
| `CtxRFX64/32.dll` | RFX effects host; **the `.hda` consumer** | `CtxRFX32.dll` is the only module in the set importing `DeviceIoControl` + `MapViewOfFile`/`OpenFileMappingW` |
| `CtxMLX64/32.dll` | MLX host (second firmware blob) | no IOCTL imports — rides the RFX/service layer |
| `CtxHdC64/32.dll` | HD-Audio control panel COM server (`ISoundCore`) | CLSID registered under `WOW6432Node` |
| `CtxAs64/32.dll` | audio-processing APO | imports `AVRT.dll`, RPCRT4 |
| `CtxDco64.dll` / `CtxDsd64.dll` / `CtxDsd.dll` | DCO effect / DSD-DoP path | — |
| `CtxSvc64.exe` / `CtxSvc32.exe` | user-mode service (`CTHDASVC`) | service delay 10000 ms |
| `CtxDef32.exe` | factory-defaults restore | — |

Load path for firmware/effects: **`CtxRFX32.dll` (32-bit client) or `CtxRFX64.dll`
→ DeviceIoControl / mapped buffer → `CtxHda.sys` → CA0132 DSP.**

## 4. COM & registry map

- `ISoundCore` CLSID `{3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3}` — registered under
  `HKCR\WOW6432Node\CLSID` → `CtxHdC32.dll` (this is why OpenAE5 must be 32-bit
  unless `CtxHdC64.dll` registration can be verified on a clean driver install).
- Co-installer: `HKLM\SOFTWARE\Creative Tech\…\Control\Creative Tech\CoInstaller`
  → `CtxDco64` / `CtxHda.ini`, `SourcePath` = DriverStore package folder (this is
  how you tell which package is *active*).
- `CtHdaCtl` key per card instance, e.g. `11020191` (VEN_1102, SUBSYS_0191):
  `CalibDelay { FrontLR, CSubLR, RearLR }`, `CTHDASVC_Delay`, SpeakerEQ data.
- SpeakerEQ: 34 headphone profiles stored as float-bit dwords in the 32-bit
  registry view (e.g. bypass-gain `1063675499` = IEEE-754 bits of 0.75).

## 5. Runtime constants observed in dumps

- **CtFxP feature groups**: 16 groups, ids `0x01000001` … `0x04020003`, mapped by
  the driver registry to names `CtxFxP`, `CtxFxP01`…`CtxFxP06`, … The AE-5 Plus
  answers on **`0x01000001` → "CtxFxP"** (the other 15 are for other cards).
- **DRS contexts**: `0x40000000`–`0x40010000`; context `0x40000000` = "Standard" (id=1).
- **Quirk**: `FirmwareVersionString` (feature `0x01000001`, param id 24) is exposed
  by the driver but fails with `0x80004005` on the card. Don't treat it as fatal.

## 6. Card firmware inside `CtxHda.sys`  *(verified)*

A block-wise diff of the 2020 vs 2022 `CtxHda.sys` `.rdata` shows the version-
specific DSP firmware **embedded in the driver itself**:

- `+0x8000 … +0x3C000` (~216 KB): **80–82 % of bytes differ between 105.55 and
  105.65**, entropy ≈ 5.0–5.6, 16-bit-word record structure; the string
  `adsp8x` occurs in the region. → main firmware image.
- Additional changed regions: `0x7C000–0x80000`, `0xA0000–0xB0000`,
  `0xC0000–0xD0A00` (end of section).

So a driver release updates the card firmware by shipping a new `CtxHda.sys`.

## 7. The `.hda` files — format fully decoded *(verified)*

Both `.hda` files are **PKCS#7-signed (Authenticode-style) firmware containers**:

```
0x000  ContentInfo SEQUENCE  (30 82 …)
         OID 1.2.840.113549.1.7.2 (signedData)
         [0] SignedData
               digestAlgorithms, contentInfo {
                 OID 1.3.6.1.4.1.311.2.3.x  (Microsoft SPC family)
                 OCTET STRING (outer wrapper, ~12,652 B / ~3,188 B)
               }, certificates [0] (4 X.509 certs), signerInfos [2]
```

Inside the wrapper, the firmware blob is the **innermost OCTET STRING**, found at
**file offset 0x1D9** (value at 0x1DD) in both files:

```
struct HdaPayload {                     // inner OCTET STRING content
  uint32 zero;                          // 0x00000000
  uint8  header[20];                    // 20-byte checksum/hash (semantics unknown;
                                        //   SHA-1 of records does NOT match)
  Record records[N];                    // N = (payloadLen - 24) / 24, exact
};
struct Record {                         // 24 bytes
  uint32 addr;                          // BIG-ENDIAN firmware address
  uint8  chunk[20];                     // 20-byte data chunk
};
```

Verified numbers:

| | `CtxRFX64.hda` | `CtxMLX64.hda` |
|---|---|---|
| inner OCTET length | 12,624 B | 2,616 B |
| record count | **525** (exact, 0 remainder) | **108** (exact) |
| first addresses | `0x040000, 0x140000, 0x240000 …` | same start |
| chunk entropy | ≈ 7.68 → **encrypted or compressed** | ≈ 7.53 |

The records are a **sparse page map**: 20-byte chunks scattered across ~2 MB of
DSP address space (RFX) / ~0.5 MB (MLX). `src/Core/Hda.cs` parses exactly this and is
used by the `--dump` report to fingerprint the installed firmware.

Custom-firmware implication: since the `.hda` blobs are **byte-identical across
both driver versions**, they are not the version discriminator — the firmware in
`CtxHda.sys` (§6) is. Re-signing a custom `.hda` needs Creative's key **or**
wherever the loader skips/permits PKCS#7 validation; that is still an open
question (§10).

## 8. SysWOW64 stack dump cross-check

The 32-bit stack exported from `C:\Windows\SysWOW64` matches the 105.65 package
file-for-file (all MD5s), and its `CtxRFX64.hda` / `CtxMLX64.hda` match the
driverstore copies — i.e. **the `.hda` files never change between packages or
release locations**. Any dump should record their fingerprints (§2 table) for
driver↔card version matching.

## 9. What OpenAE5 now adds from this

1. `src/Core/Hda.cs` — `.hda` parser (PKCS#7 wrapper → inner payload → record table),
   fingerprint database, and `DriverInfo` which scans
   `%WinDir%\DriverStore\FileRepository` for the installed package(s) and prints
   package folder, `DriverVer`, `CtxHda.sys` hashes, and parsed `.hda` info.
2. `--dump` gains a **"Driver package and firmware files"** section (see the
   `Diagnostics.cs` patch note in the commit).
3. `DriverModels` — SUBSYS→product table, CtFxP group range, DRS context range
   as commented constants for future features.

## 10. Open questions / next steps

- The exact 16-entry CtFxP name table (only the range and the AE-5 Plus member are
  confirmed; restore verbatim from a full `CtHdaCtl`/DriverVer registry dump).
- Whether `CtxHdC64.dll`'s own reg script registers the CLSID 64-bit-clean on a
  driver-only install (would enable an x64 OpenAE5 build).
- Purpose of the 20-byte payload header (not the SHA-1 of the record set).
- Where PKCS#7 validation of `.hda` happens (CtxRFX DLL vs `CtxHda.sys`) — the
  blocker for custom firmware.
- `DEV_0013` / `DEV_0015` install variants — which cards map to which.

# Building with a newer toolchain — and why the app stays C# / x86

Assessment of moving off the Windows-bundled C# compiler, and off C# entirely.

## The one hard constraint

The Creative driver registers a **32-bit** COM server (`CtxHdC32.dll`, CLSID
`3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3`). A 64-bit process cannot activate it, so
whatever we build must run as a **32-bit (x86) process**. That is a process
constraint, not a language or framework-version constraint: a 32-bit process can
be produced by .NET Framework 4.8, modern .NET, Rust, Go, or Python alike.

## Option 1 (done): newer compiler, same runtime — .NET Framework 4.8 / Roslyn

`build.cmd` and `tests\run.cmd` now prefer the **Roslyn C# compiler** shipped
with Visual Studio / VS Build Tools (any edition), falling back to the
C# 5 compiler in `%windir%\Microsoft.NET\Framework\v4.0.30319`.

- `/langversion:latest` is passed only to Roslyn; the old compiler gets none.
- `/platform:x86`, `/warnaserror`, `/debug+` are unchanged.
- Roslyn resolves `System.Windows.Forms` / `System.Drawing` from the
  .NET Framework 4.8 runtime installed **in-place** on Windows 10/11 — no SDK,
  no NuGet, and no separate targeting pack needed. Verified: the untouched
  source builds warning-free with `/warnaserror` and all 90 tests pass.
- Result: modern compiler diagnostics and language version, identical runtime
  and identical ~170 KB single exe. This is the recommended default.

Note: an MSBuild `.csproj` targeting `v4.8` (or `v4.0`) needs a reference-
assemblies *targeting pack*, which is not installed by default and is not
shipped by VS 2026 Build Tools alone — the `csc`-based scripts above exist
precisely to avoid that dependency. Do not add a `.csproj` unless a targeting
pack or an SDK is installed.

## Option 2 (feasible, bigger step): modern .NET 8+ (`net8.0-windows`, x86)

WinForms, `System.Drawing` (GDI+), `Microsoft.Win32.Registry`, COM interop
(`[ComImport]`, `Marshal`, `StructLayout`) and P/Invoke all exist in the
WindowsDesktop runtime, and **x86 WindowsDesktop runtime packs exist**
(e.g. `Microsoft.WindowsDesktop.App` 8.0 x86), so a 32-bit COM client is still
possible with `PlatformTarget=x86`. The API surface used here is almost entirely
compatible — no framework-only API was found that would need rework. What
changes:

- Needs an SDK-style project + the .NET SDK (not the runtime alone) — this
  machine has runtimes only, so a raw-`csc` probe against the shared-framework
  assemblies was inconclusive and no net8 build is shipped yet.
- `AssemblyInfo.cs` becomes project properties; `System.Drawing.Common` is
  pulled in by WinForms; `Application` / `NotifyIcon` behaviour is the modern
  WinForms stack, which must be re-tested on hardware (tray icon, hotkeys,
  owner-drawn controls).
- Distribution trade-off: framework-dependent net8 still needs the
  WindowsDesktop runtime installed (~200 MB, preinstalled on most machines);
  self-contained / single-file is ~70–100 MB vs ~170 KB for the Framework exe.
  For a tray utility, that is a real cost for little user benefit.
- Migration would be a mechanical conversion, not a rewrite — keep `Com.cs`
  and `Card.cs` byte-for-byte as the COM contract, convert the project, then
  run the existing tests plus a hardware pass.

## Option 3: a "safer" language — not recommended

C# is already memory-safe (GC, no manual pointer ownership). The genuinely
unsafe parts are the COM marshaling structs in `Com.cs` (`Pack=2/4`, explicit
layouts — the vtable order *is* the contract) and the native handles in
`TrayApp`/`Theme` (`Icon.FromHandle`, `DestroyIcon`, `Marshal.AllocHGlobal`).
A different language does not remove those; it moves them into `unsafe` code:

- **Rust** — strong memory safety for the app logic, but the WinForms UI
  (750 lines of owner-drawn controls in `Widgets.cs`) becomes raw Win32 via
  `windows-rs`, and COM interop is still `unsafe` with hand-written vtable
  layouts. A full UI rewrite for no functional gain.
- **Go** — no WinForms; COM via `syscall`/`ole32` is painful and unsafe,
  and the UI would be a new framework (Wails/WebView or raw Win32). The
  profile-verification logic ports easily; the app does not.
- **Python** — `pywin32` + PyInstaller x86 is possible, but slower startup,
  a much larger packaged footprint, and GIL/threading trade-offs for a tray
  app that lives for weeks. The safety gain is nil: COM calls are still
  opaque native calls.

If safety is the goal, spend the effort inside C#: keep the COM layer isolated
in `Com.cs`/`Card.cs` (already the case), keep the pure-logic tests growing
(they are the safety net), and optionally enable nullable reference types
incrementally — `warnaserror` already keeps the build honest.

## Recommendation

1. Keep `build.cmd` (Roslyn, x86, Framework 4.8 runtime) as the supported build.
2. Only move to `net8.0-windows` x86 if a feature actually needs it (e.g. a
   runtime-only API) and accept the distribution cost.
3. Do not rewrite in another language: the constraint is the 32-bit COM
   contract, not C#.

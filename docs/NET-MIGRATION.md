# .NET 11 — and why the app stays C# / x86

The app targets `net11.0-windows` (it used .NET Framework 4.8 up to version 1.1.0).

## The one hard constraint

The Creative driver registers a **32-bit** COM server (`CtxHdC32.dll`, CLSID
`3C0E7BA7-F9C3-460F-BCBE-FC91A06EF3F3`). A 64-bit process cannot activate it, so
whatever we build must run as a **32-bit (x86) process**. That is a process
constraint, not a language or framework-version constraint: a 32-bit process can
be produced by .NET Framework 4.8, modern .NET, Rust, Go, or Python alike.

## What the move from .NET Framework changed

- SDK-style projects replace the direct `csc` calls: `OpenAE5.csproj`, `tests/ProfileTests.csproj`,
  `tools/LangCheck.csproj`. `AssemblyInfo.cs` became project properties.
- `Com.cs`, the COM contract with the driver, is unchanged.
- `Process.Start` needs `UseShellExecute = true` to open a web page or folder.
- Code page 1252 (driver INF files, read by `--dump`) needs `CodePagesEncodingProvider` registered.
- Obsolete `*CryptoServiceProvider` and `Thread.VolatileRead` calls were replaced.
- Since 1.2.0 the windows are WPF with the Fluent theme. WinForms is still referenced for the notification icon,
  hotkeys and the card thread. The Fluent theme switch (`ThemeMode`) is experimental, so warning `WPF0001` is off.

The cost: the exe is no longer self-sufficient on a stock Windows. It is a single framework-dependent exe
that needs the **.NET 11 Desktop Runtime, x86**, which Windows does not include. A
self-contained build (`dotnet publish -c Release --self-contained`) avoids that but is many times larger.

## Option 3: a "safer" language — not recommended

C# is already memory-safe (GC, no manual pointer ownership). The genuinely
unsafe parts are the COM marshaling structs in `Com.cs` (`Pack=2/4`, explicit
layouts — the vtable order *is* the contract) and the native handles in
`TrayController` (`Icon.FromHandle`, `DestroyIcon`).
A different language does not remove those; it moves them into `unsafe` code:

- **Rust** — strong memory safety for the app logic, but the WPF UI
  has to be rewritten on raw Win32 or another toolkit, and COM interop is still `unsafe` with hand-written vtable
  layouts. A full UI rewrite for no functional gain.
- **Go** — no WPF; COM via `syscall`/`ole32` is painful and unsafe,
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

## Before releasing

Check on Windows with a real card: output switch, Direct Mode save and restore, profiles, tray icon and menu,
hotkeys, start with Windows, Mica, fonts and the folded sidebar at 100% and 150% scaling, the GitHub and log-folder buttons, `--dump`.

@echo off
rem Builds and runs the profile-verification tests. They need no sound card: the card's reported
rem ranges are faked. Uses the same compiler selection as build.cmd (Roslyn from VS Build Tools
rem if present, otherwise the C# compiler that ships with Windows).
set CSC=
set PF86=%ProgramFiles(x86)%
if not defined PF86 set PF86=C:\Program Files (x86)
set PF64=%ProgramFiles%
if not defined PF64 set PF64=C:\Program Files
for %%P in ("%PF86%" "%PF64%") do (
  for %%E in (BuildTools Community Professional Enterprise Preview) do (
    for /d %%V in ("%%~fP\Microsoft Visual Studio\*") do (
      if exist "%%~fV\%%E\MSBuild\Current\Bin\Roslyn\csc.exe" set "CSC=%%~fV\%%E\MSBuild\Current\Bin\Roslyn\csc.exe"
    )
  )
)
if "%windir%"=="" set "windir=%SystemRoot%"
if "%windir%"=="" set "windir=C:\Windows"
if not defined CSC set CSC=%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" echo Could not find a C# compiler - looked for VS Build Tools Roslyn and %windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" exit /b 1
set LANGVER=
if not "%CSC:Roslyn=%"=="%CSC%" set LANGVER=/langversion:latest
if not exist bin mkdir bin
"%CSC%" /nologo /debug+ /warnaserror %LANGVER% /platform:x86 /out:bin\ProfileTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:lang\en.lang,lang.en.lang /resource:lang\de.lang,lang.de.lang src\Lang.cs src\Com.cs src\Card.cs src\Profiles.cs src\AtomicFile.cs src\AppPaths.cs src\AssemblyInfo.cs src\Hda.cs src\Automation.cs src\Hotkey.cs src\EqPresets.cs src\Hardware.cs src\Diagnostics.cs tests\LogStub.cs tests\ProfileTests.cs
if errorlevel 1 exit /b 1
bin\ProfileTests.exe
exit /b %errorlevel%

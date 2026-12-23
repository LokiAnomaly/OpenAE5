@echo off
rem Builds bin\OpenAE5.exe. Must be 32-bit (x86): the sound card's COM server is 32-bit only.
rem Prefers the modern Roslyn C# compiler from Visual Studio / VS Build Tools (any edition),
rem which compiles against the .NET Framework 4.8 runtime installed in-place on Windows 10/11.
rem Falls back to the C# compiler that ships with Windows itself (C# 5, no /langversion flag).
rem No SDK and no NuGet / targeting pack needed either way.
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
rem Check the translations in lang\ and list them for embedding (see tools\LangCheck.cs).
"%CSC%" /nologo /warnaserror %LANGVER% /out:bin\LangCheck.exe src\Lang.cs tools\LangCheck.cs
if errorlevel 1 exit /b 1
bin\LangCheck.exe lang src bin\lang.rsp
if errorlevel 1 exit /b 1
"%CSC%" /nologo /debug+ /warnaserror /target:winexe /platform:x86 %LANGVER% /win32icon:assets\OpenAE5.ico /win32manifest:assets\OpenAE5.manifest /out:bin\OpenAE5.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Accessibility.dll @bin\lang.rsp src\*.cs
if errorlevel 1 exit /b 1
echo Built bin\OpenAE5.exe with %CSC%

@echo off
rem Builds and runs the profile-verification tests. They need no sound card: the card's reported
rem ranges are faked. Uses the C# compiler that ships with Windows.
if "%windir%"=="" set "windir=%SystemRoot%"
if "%windir%"=="" set "windir=C:\Windows"
set CSC=%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find %CSC%
  exit /b 1
)
if not exist bin mkdir bin
"%CSC%" /nologo /debug+ /warnaserror /platform:x86 /out:bin\ProfileTests.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\Com.cs src\Card.cs src\Profiles.cs src\AtomicFile.cs src\AppPaths.cs src\AssemblyInfo.cs src\Hda.cs tests\ProfileTests.cs
if errorlevel 1 exit /b 1
bin\ProfileTests.exe
exit /b %errorlevel%

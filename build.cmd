@echo off
rem Builds bin\OpenAE5.exe with the C# compiler that ships with Windows (no SDK needed).
rem Must be 32-bit (x86): the sound card's COM server is 32-bit only.
if "%windir%"=="" set "windir=%SystemRoot%"
if "%windir%"=="" set "windir=C:\Windows"
set CSC=%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find %CSC%
  exit /b 1
)
if not exist bin mkdir bin
"%CSC%" /nologo /debug+ /warnaserror /target:winexe /platform:x86 /win32icon:assets\OpenAE5.ico /out:bin\OpenAE5.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
echo Built bin\OpenAE5.exe

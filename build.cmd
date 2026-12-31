@echo off
rem The app is 32-bit (x86) because the sound card's COM server is 32-bit only.
if exist "%~dp0bin" rmdir /s /q "%~dp0bin"
rem Check the translations before they are embedded (see tools\LangCheck.cs).
if not exist "%~dp0bin" mkdir "%~dp0bin"
dotnet run --project "%~dp0tools\LangCheck.csproj" -- "%~dp0lang" "%~dp0src" "%~dp0bin\lang.rsp"
if errorlevel 1 exit /b 1
dotnet publish "%~dp0OpenAE5.csproj" -c Release -o "%~dp0bin"
if errorlevel 1 exit /b 1
rem The Mica check opens a window, so it is skipped on a build server (GitHub Actions sets CI).
if defined CI goto :published
start /wait "" "%~dp0bin\OpenAE5.exe" --verify-mica
if errorlevel 1 (echo Mica NOT granted or app failed) else (echo Mica granted)
:published
echo Published files:
dir /b "%~dp0bin"

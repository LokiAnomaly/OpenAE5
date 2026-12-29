@echo off
if exist "%~dp0..\bin\avalonia" rmdir /s /q "%~dp0..\bin\avalonia"
rem Check the translations before they are embedded (see tools\LangCheck.cs).
if not exist "%~dp0..\bin" mkdir "%~dp0..\bin"
dotnet run --project "%~dp0..\tools\LangCheck.csproj" -- "%~dp0..\lang" "%~dp0..\src" "%~dp0..\bin\lang.rsp"
if errorlevel 1 exit /b 1
dotnet publish "%~dp0OpenAE5.Avalonia.csproj" -c Release -o "%~dp0..\bin\avalonia"
if errorlevel 1 exit /b 1
rem The Mica check opens a window, so it is skipped on a build server (GitHub Actions sets CI).
if defined CI goto :published
start /wait "" "%~dp0..\bin\avalonia\OpenAE5.Avalonia.exe" --verify-mica
if errorlevel 1 (echo Mica NOT granted or app failed) else (echo Mica granted)
:published
echo Published files:
dir /b "%~dp0..\bin\avalonia"

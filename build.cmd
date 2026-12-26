@echo off
rem Builds bin\OpenAE5.exe with the .NET 11 SDK. The app is 32-bit (x86) because the sound card's COM
rem server is 32-bit only. The first build downloads the x86 app host from NuGet.
rem The exe needs the .NET 11 Desktop Runtime (x86) to run.
where dotnet >nul 2>nul
if errorlevel 1 echo Could not find "dotnet" - install the .NET 11 SDK: https://dotnet.microsoft.com/download/dotnet/11.0
if errorlevel 1 exit /b 1
if not exist bin mkdir bin
rem Check the translations in lang\ (see tools\LangCheck.cs). The list it writes is not needed: the project embeds lang\*.lang.
dotnet run --project tools\LangCheck.csproj -- lang src bin\lang.rsp
if errorlevel 1 exit /b 1
dotnet publish OpenAE5.csproj -c Release -o bin
if errorlevel 1 exit /b 1
echo Built bin\OpenAE5.exe

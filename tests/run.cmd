@echo off
rem Builds and runs the profile-verification tests. They need no sound card: the card's reported
rem ranges are faked. Needs the .NET 10 SDK.
dotnet run --project tests\ProfileTests.csproj -c Release
exit /b %errorlevel%

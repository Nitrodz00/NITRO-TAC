@echo off
setlocal
cd /d "%~dp0"
echo === NITRO TAC 3.0 Build & Test ===
dotnet build NITRO_TAC.slnx -c Release --nologo
if errorlevel 1 exit /b 1
dotnet run --project tests\NitroTac.Tests\NitroTac.Tests.csproj -c Release --no-build
if errorlevel 1 exit /b 1
dotnet publish src\NitroTac.App\NitroTac.App.csproj -c Release -r win-x64 --self-contained false -o dist --nologo
if errorlevel 1 exit /b 1
echo.
echo Build succeeded! Executable: dist\NitroTac.exe
pause

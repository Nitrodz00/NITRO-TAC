@echo off
setlocal
cd /d "%~dp0"
echo === NITRO TAC Build, Test & Installer ===

for /f "usebackq delims=" %%v in (`powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\get-version.ps1"`) do set "APP_VERSION=%%v"
if not defined APP_VERSION (
  echo ERROR: Could not read version from Directory.Build.props.
  exit /b 1
)
set "APP_VERSION4=%APP_VERSION%.0"
echo Version: %APP_VERSION%

dotnet build NITRO_TAC.slnx -c Release --nologo
if errorlevel 1 exit /b 1

dotnet run --project tests\NitroTac.Tests\NitroTac.Tests.csproj -c Release --no-build
if errorlevel 1 exit /b 1

echo.
echo Publishing self-contained Windows x64 payload...
if exist "staging\installer\NitroTac" rmdir /s /q "staging\installer\NitroTac"
dotnet publish src\NitroTac.App\NitroTac.App.csproj -c Release -r win-x64 --self-contained true -o staging\installer\NitroTac --nologo
if errorlevel 1 exit /b 1

if not exist "staging\installer\NitroTac\NitroTac.exe" (
  echo ERROR: Published NitroTac.exe was not found.
  pause
  exit /b 1
)
if not exist "staging\installer\NitroTac\Assets\app-icon.ico" (
  echo ERROR: Published Assets\app-icon.ico was not found.
  pause
  exit /b 1
)
if not exist "staging\installer\NitroTac\Assets\Keymaps\com.tencent.ig.keymap.xml" (
  echo ERROR: Published bundled keymap was not found.
  pause
  exit /b 1
)
if not exist "staging\installer\NitroTac\Assets\Audio\pubg-theme.mp3" (
  echo ERROR: Published bundled background music was not found.
  pause
  exit /b 1
)

set "ISCC=%ProgramFiles%\Inno Setup 7\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe"
if not exist "%ISCC%" (
  echo.
  echo ERROR: Inno Setup compiler ^(ISCC.exe^) was not found.
  echo Install Inno Setup 6 or 7 from https://jrsoftware.org/isdl.php and run build.bat again.
  pause
  exit /b 1
)

echo Compiling installer with "%ISCC%"...
"%ISCC%" "/DMyAppVersion=%APP_VERSION%" "/DMyAppShortVersion=%APP_VERSION%" "/DMyAppVersion4=%APP_VERSION4%" "installer\NITRO_TAC.iss"
if errorlevel 1 exit /b 1

echo.
echo Build succeeded! Installer output in dist\:
for %%F in ("dist\NITRO_TAC_*_Setup.exe") do echo   %%~nxF
pause

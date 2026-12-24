@echo off
echo [1/3] Checking environment...

where cmake >nul 2>nul
if errorlevel 1 (
  echo [ERROR] CMake not found. Please install it: https://cmake.org/download/
  pause
  exit /b 1
)

echo [2/3] Building...
if not exist build mkdir build
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --config Release
if errorlevel 1 (
  echo [ERROR] Build failed.
  echo SOLUTION: Make sure you opened "Developer Command Prompt for VS" 
  echo and ran build.bat from there!
  pause
  exit /b 1
)

echo [3/3] Running tests...
if exist "build\Release\nitro_tac_tests.exe" build\Release\nitro_tac_tests.exe
if exist "build\nitro_tac_tests.exe" build\nitro_tac_tests.exe

echo.
echo SUCCESS! Your benchmark is ready at: build\Release\nitro_tac.exe
pause
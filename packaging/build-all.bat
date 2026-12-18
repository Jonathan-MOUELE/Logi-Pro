@echo off
setlocal
echo ============================================================
echo   OpenCraft Studio - Compilation Windows + macOS
echo ============================================================
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-windows.ps1"
if errorlevel 1 exit /b 1

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-macos-from-windows.ps1" -Arch osx-arm64
if errorlevel 1 exit /b 1

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-macos-from-windows.ps1" -Arch osx-x64
if errorlevel 1 exit /b 1

echo.
echo Termine ! Exécutables disponibles dans le dossier dist\ :
echo   - dist\win-x64\OpenCraftStudio.exe
echo   - dist\osx-arm64\OpenCraft Studio.app  (Mac Apple Silicon M1-M4)
echo   - dist\osx-x64\OpenCraft Studio.app    (Mac Intel)
endlocal

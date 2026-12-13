@echo off
if not exist "%~dp0tools\launch.ps1" (
    echo.
    echo ============================================================
    echo   [ERROR] Game core files not found!
    echo.
    echo   Please extract the ENTIRE ZIP archive to a folder first,
    echo   then double-click this launcher inside the extracted folder.
    echo   Do NOT run directly inside the ZIP archive viewer!
    echo ============================================================
    echo.
    pause
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0tools\launch.ps1"
if errorlevel 1 pause

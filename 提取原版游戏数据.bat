@echo off
if not exist "%~dp0tools\extract_ruina.ps1" (
    echo.
    echo ============================================================
    echo   [ERROR] Extractor script not found!
    echo.
    echo   Please extract the ENTIRE ZIP archive to a folder first,
    echo   then double-click this file inside the extracted folder.
    echo   Do NOT run directly inside the ZIP archive viewer!
    echo ============================================================
    echo.
    pause
    exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0tools\extract_ruina.ps1"
if errorlevel 1 pause

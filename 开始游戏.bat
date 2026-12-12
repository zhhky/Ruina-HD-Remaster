@echo off
chcp 65001 >nul
title 《废都物语》高清重制版 启动器

set "GAME_DIR=%~dp0"
if "%GAME_DIR:~-1%"=="\" set "GAME_DIR=%GAME_DIR:~0,-1%"

if not exist "%GAME_DIR%\server.ps1" goto :NOT_EXTRACTED
if not exist "%GAME_DIR%\index.html" goto :NOT_EXTRACTED

if not exist "%GAME_DIR%\data\database.json" goto :NEED_DATA_EXTRACT
if not exist "%GAME_DIR%\assets_original\Sound" goto :NEED_DATA_EXTRACT
goto :CHECK_HD

:NEED_DATA_EXTRACT
echo.
echo [提示] 尚未检测到已提取的原版游戏数据（data\ 或 assets_original\Sound\），正在启动一键提取器...
echo 请在弹窗中选择您电脑上的原版《废都物语》游戏目录（如 Ruina\game）。
echo.
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%GAME_DIR%\tools\extract_ruina.ps1" -NoLaunchPrompt
if errorlevel 1 (
    echo.
    echo [提示] 未完成原版数据提取，无法启动游戏。您也可以稍后单独双击「提取原版游戏数据.bat」。
    pause
    exit /b 1
)

:CHECK_HD
if not exist "%GAME_DIR%\assets_hd\manifest.json" (
    echo.
    echo ============================================================
    echo   【提示】未检测到高清资源包（assets_hd\manifest.json）！
    echo.
    echo   请先从 GitHub Releases 下载高清资源包（assets_hd.zip），
    echo   并将其解压到当前目录下的 assets_hd\ 文件夹中后再启动游戏。
    echo ============================================================
    echo.
    pause
    exit /b 1
)

echo.
echo 正在启动《废都物语》高清重制版，请稍候...
powershell -NoProfile -ExecutionPolicy Bypass -File "%GAME_DIR%\server.ps1" -Port 28765 -OpenBrowser
if errorlevel 1 (
    echo.
    echo [提示] 游戏服务已退出或启动遇到问题，请查看上方提示信息。
    pause
)
exit /b 0

:NOT_EXTRACTED
echo.
echo ============================================================
echo   【提示】未检测到游戏核心文件！
echo.
echo   请先将整个压缩包“全部解压”到电脑的文件夹中，
echo   然后再进入解压后的文件夹双击「开始游戏.bat」。
echo   （请不要在压缩软件窗口里直接双击运行！）
echo ============================================================
echo.
pause
exit /b 1

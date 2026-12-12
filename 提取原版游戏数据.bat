@echo off
chcp 65001 >nul
title 废都物语高清重制版 — 原版数据一键提取器
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0tools\extract_ruina.ps1"
if errorlevel 1 (
    echo.
    pause
)

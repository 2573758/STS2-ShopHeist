@echo off
chcp 65001 >nul
title 商店大劫案 (ShopHeist) - 一键编译安装工具
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
echo.
pause

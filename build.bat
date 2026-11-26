@echo off
chcp 65001 >nul
cd /d "%~dp0"
title Build
python -u build.py
if errorlevel 1 (echo [ERROR] BUILD FAILED) else (echo [OK] BUILD COMPLETE)
if "%~1"=="" pause

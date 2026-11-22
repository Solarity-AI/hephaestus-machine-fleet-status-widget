@echo off
rem Builds and installs the Machines widget for the current user (no admin, no downloads), then starts it.
title Install Machines Widget
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
pause

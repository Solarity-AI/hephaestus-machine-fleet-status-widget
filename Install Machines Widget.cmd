@echo off
rem SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
rem SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
rem Builds and installs the Machines widget for the current user (no admin, no downloads), then starts it.
title Install Machines Widget
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
pause

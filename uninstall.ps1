# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Stops the Machines widget and removes it, its scheduled task, its state file and its log, and the hourly release check.
# Run:  powershell -ExecutionPolicy Bypass -File uninstall.ps1
$dir = Join-Path $env:USERPROFILE '.local\state\machines-widget'
Unregister-ScheduledTask -TaskName 'Machines Widget' -Confirm:$false -ErrorAction SilentlyContinue
# The hourly release check goes too: its task and its folder under %LOCALAPPDATA%\Solarity\widget-updates.
# The menu runs the copy in $dir (install.ps1 puts the updater next to it); the repo's copy works the same way.
$updater = @((Join-Path $PSScriptRoot 'widget-release-update.ps1'),
    (Join-Path $env:LOCALAPPDATA 'Solarity\widget-updates\machines-widget\widget-release-update.ps1')) |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($updater) {
    & (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -NonInteractive -ExecutionPolicy Bypass `
        -File $updater -Unregister -Widget 'Machines Widget' 2>&1 | Out-Null
}
Unregister-ScheduledTask -TaskName 'Machines Widget release update' -Confirm:$false -ErrorAction SilentlyContinue
# Its running probes (ssh.exe, gh.exe, claude.exe) do not end with it: note them first, stop them after.
$kids = @(foreach ($w in @(Get-Process MachinesWidget -ErrorAction SilentlyContinue)) {
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$($w.Id)" -ErrorAction SilentlyContinue | ForEach-Object { $_.ProcessId } })
Get-Process MachinesWidget -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
# Not itself: the widget's Uninstall menu item starts this script as the widget's child.
foreach ($k in $kids) { if ($k -ne $PID) { Stop-Process -Id $k -Force -ErrorAction SilentlyContinue } }
# Ending can take several seconds; the exe stays locked until it has.
$deadline = (Get-Date).AddSeconds(30)
while ((Get-Process MachinesWidget -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
Start-Sleep -Milliseconds 300
try { Set-Location -LiteralPath $env:USERPROFILE } catch { }
Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
if ((Get-Process MachinesWidget -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath $dir)) { Write-Host 'X The widget is still running or its folder is in use; run this again.' -ForegroundColor Red; exit 1 }
Write-Host 'OK Removed the Machines widget.' -ForegroundColor Green

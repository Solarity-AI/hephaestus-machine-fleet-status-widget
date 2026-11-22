# Stops the Machines widget and removes it, its scheduled task, its state file and its log.
# Run:  powershell -ExecutionPolicy Bypass -File uninstall.ps1
Unregister-ScheduledTask -TaskName 'Machines Widget' -Confirm:$false -ErrorAction SilentlyContinue
Get-Process MachinesWidget -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process MachinesWidget -ErrorAction SilentlyContinue | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300
Remove-Item (Join-Path $env:USERPROFILE '.local\state\machines-widget') -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Write-Host 'OK Removed the Machines widget.' -ForegroundColor Green

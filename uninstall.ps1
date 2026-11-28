# Stops the Machines widget and removes it, its scheduled task, its state file and its log.
# Run:  powershell -ExecutionPolicy Bypass -File uninstall.ps1
$dir = Join-Path $env:USERPROFILE '.local\state\machines-widget'
Unregister-ScheduledTask -TaskName 'Machines Widget' -Confirm:$false -ErrorAction SilentlyContinue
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
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
if ((Get-Process MachinesWidget -ErrorAction SilentlyContinue) -or (Test-Path $dir)) { Write-Host 'X The widget is still running or its folder is in use; run this again.' -ForegroundColor Red; exit 1 }
Write-Host 'OK Removed the Machines widget.' -ForegroundColor Green

# Builds the Machines widget with Windows' built-in C# compiler (nothing is downloaded), installs it to
# ~\.local\state\machines-widget, and starts it now, at every sign-in and again within 5 minutes whenever it is not
# running (a scheduled task; the widget's mutex makes an extra start a no-op). The widget's right-click menu turns
# that task on and off (Start with Windows) and starts the uninstall.ps1 copied next to the exe.
# Run:  powershell -ExecutionPolicy Bypass -File install.ps1
$ErrorActionPreference = 'Stop'

function Write-Step([string]$mark, [string]$text, [string]$color) { Write-Host ''; Write-Host "$mark $text" -ForegroundColor $color }

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }

# The widget and the shared widget strip it sits in (WidgetStrip.cs, the same file in every Solarity widget).
$src = @((Join-Path $PSScriptRoot 'src\MachinesWidget.cs'), (Join-Path $PSScriptRoot 'src\WidgetStrip.cs'))
# Not under AppData: run from inside the Claude desktop app (an MSIX package), writes to AppData land in the package's
# private copy, so Task Scheduler would find no exe there.
$dir = Join-Path $env:USERPROFILE '.local\state\machines-widget'
$exe = Join-Path $dir 'MachinesWidget.exe'
New-Item -ItemType Directory -Force $dir | Out-Null

# Stop a running copy so the exe can be replaced; a reinstall also ends "Close until the next sign-in".
# Wait until it has exited: Windows keeps the exe locked for a moment after the kill.
function Stop-Widget {
    # Its running probes (ssh.exe, gh.exe, claude.exe) do not end with it: note them first, stop them after.
    $kids = @(foreach ($w in @(Get-Process MachinesWidget -ErrorAction SilentlyContinue)) {
        Get-CimInstance Win32_Process -Filter "ParentProcessId=$($w.Id)" -ErrorAction SilentlyContinue | ForEach-Object { $_.ProcessId } })
    Get-Process MachinesWidget -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    foreach ($k in $kids) { Stop-Process -Id $k -Force -ErrorAction SilentlyContinue }
    # Ending can take several seconds; the exe stays locked until it has.
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Process MachinesWidget -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Milliseconds 500
}
Stop-Widget
Remove-Item (Join-Path $dir 'closed.txt'), (Join-Path $dir 'running.txt') -ErrorAction SilentlyContinue

for ($try = 1; $try -le 5; $try++) {
    & $csc /nologo /codepage:65001 /optimize+ /target:winexe "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Management.dll $src
    if ($LASTEXITCODE -eq 0) { break }
    # The scheduled task may have started the old exe again in the meantime: stop it and try once more.
    Stop-Widget
    Start-Sleep -Seconds 2
}
if ($LASTEXITCODE -ne 0) { Write-Step 'X' 'Build failed' 'Red'; throw 'Build failed' }
Write-Step 'OK' "Built $exe" 'Green'

# The widget's Uninstall menu item runs this copy (the repo folder may be gone or moved).
Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') (Join-Path $dir 'uninstall.ps1') -Force

$task = 'Machines Widget'
$user = "$env:USERDOMAIN\$env:USERNAME"
$logon = New-ScheduledTaskTrigger -AtLogOn -User $user
$every = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5)
$logon.Repetition = $every.Repetition
$action = New-ScheduledTaskAction -Execute $exe -WorkingDirectory $dir
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
# Priority 4 = normal (the default, 7, is below normal: under full CPU load the probes then wait seconds to start).
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable `
  -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) -Priority 4
Register-ScheduledTask -TaskName $task -Action $action -Trigger @($logon, $every) -Principal $principal -Settings $settings `
  -Description 'Taskbar pill: the state of the 5 machines (Zeus, Hades, Poseidon, Helios, Ares). Restarts the widget if it is not running.' -Force | Out-Null
Write-Step 'OK' "Scheduled task '$task' (at sign-in and every 5 minutes)" 'Green'

Start-ScheduledTask -TaskName $task
Start-Sleep -Seconds 2
# Right after the old copy is stopped, Task Scheduler may still count it as running and ignore the start (IgnoreNew);
# start the exe itself then (its mutex keeps it to one copy).
if (-not (Get-Process MachinesWidget -ErrorAction SilentlyContinue)) {
    Start-Process -FilePath $exe -WorkingDirectory $dir
    Start-Sleep -Seconds 2
}
if (-not (Get-Process MachinesWidget -ErrorAction SilentlyContinue)) { Write-Step 'X' 'Installed, but the widget is not running' 'Red'; throw 'Installed, but the widget is not running' }
# A start usually reports in within 2 s, but once took about 40 s on Zeus (cause not found): wait up to 90 s.
$deadline = (Get-Date).AddSeconds(90)
while (-not (Test-Path (Join-Path $dir 'running.txt')) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
if (-not (Test-Path (Join-Path $dir 'running.txt'))) { Write-Step 'X' 'Running, but the widget did not report in within 90 s (no running.txt)' 'Red'; throw 'Running, but the widget did not report in (no running.txt)' }
Write-Step 'OK' 'The widget is running; its first check takes up to 30 seconds' 'Green'
Write-Host "   State: $(Join-Path $dir 'status.json')"
Write-Host "   Log:   $(Join-Path $dir 'widget.log')"

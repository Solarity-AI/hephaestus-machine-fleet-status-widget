# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Builds the Machines widget with Windows' built-in C# compiler (nothing is downloaded), installs it to
# ~\.local\state\machines-widget, and starts it now, at every sign-in and again within 5 minutes whenever it is not
# running (a scheduled task; the widget's mutex makes an extra start a no-op). The widget's right-click menu turns
# that task on and off (Start with Windows) and starts the uninstall.ps1 copied next to the exe.
# An update is safe: the new exe is built next to the installed one and must pass its self-test (--selftest) before
# it replaces it; the installed exe is kept as MachinesWidget.old.exe until the new one runs and reports in, and is
# put back and restarted when it does not (tools/install-swap.ps1).
# Last, it turns on the hourly release check (widget-release-update.ps1, task "Machines Widget release update", every
# hour from 1 hour after this install), which installs a newer GitHub release the same way; a failure there is a note,
# never a failed install.
# From an app sandbox (the Claude desktop app's shell) it re-runs itself once through a temporary per-user scheduled
# task outside the sandbox (Invoke-OutsideSandbox), shows that run's output and removes the task (#161).
# Run:  powershell -ExecutionPolicy Bypass -File install.ps1
param(
    # Internal: set when the installer re-runs itself through Task Scheduler; its output goes to this transcript.
    [string]$TaskLog
)
$ErrorActionPreference = 'Stop'
if ($TaskLog) { try { Start-Transcript -LiteralPath $TaskLog -Force | Out-Null } catch { } }
# A failed run under -TaskLog still ends its transcript with the exit code the sandboxed caller waits for.
trap { if ($TaskLog) { Write-Host "X $_"; Write-Host 'INSTALLER-EXIT:1'; try { Stop-Transcript | Out-Null } catch { } }; break }

function Write-Step([string]$mark, [string]$text, [string]$color) { Write-Host ''; Write-Host "$mark $text" -ForegroundColor $color }

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }

# The widget and the shared widget strip it sits in (WidgetStrip.cs, the same file in every Solarity widget).
$src = @((Join-Path $PSScriptRoot 'src\MachinesWidget.cs'), (Join-Path $PSScriptRoot 'src\WidgetStrip.cs'))
# Not under AppData: run from inside the Claude desktop app (an MSIX package), writes to AppData land in the package's
# private copy, so Task Scheduler would find no exe there.
$dir = Join-Path $env:USERPROFILE '.local\state\machines-widget'
$exe = Join-Path $dir 'MachinesWidget.exe'
$new = Join-Path $dir 'MachinesWidget.new.exe'
$report = Join-Path $dir 'selftest.txt'
. (Join-Path $PSScriptRoot 'tools\install-swap.ps1')
. (Join-Path $PSScriptRoot 'tools\release-update.ps1')
New-Item -ItemType Directory -Force $dir | Out-Null

# Inside an app sandbox the hourly release check cannot be registered (#161): run the whole install outside it instead.
# When that run never starts (-1), install here as before, without the release check.
$sandboxed = $false
if (-not $TaskLog -and (Test-AppDataRedirected)) {
    Write-Step '!' 'This shell runs inside an app sandbox: re-running the installer through Task Scheduler, outside it...' 'Yellow'
    $outside = Invoke-OutsideSandbox -Installer $PSCommandPath -Log (Join-Path $dir 'install-last.log')
    if ($outside -ge 0) { exit $outside }
    $sandboxed = $true
    Write-Step '!' 'Installing from this shell instead; the hourly release check stays off.' 'Yellow'
}

# Stop a running copy so the exe can be replaced; a reinstall also ends "Close until the next sign-in".
# Wait until it has exited: Windows keeps the exe locked for a moment after the kill.
function Stop-Widget {
    # Its running probes (ssh.exe, gh.exe, claude.exe) and their grandchildren do not end with it: stop each widget
    # process tree first, then fall back to Stop-Process on any remaining widget or direct child processes.
    $procs = @(Get-Process MachinesWidget -ErrorAction SilentlyContinue)
    $kids = @(foreach ($w in $procs) {
        Get-CimInstance Win32_Process -Filter "ParentProcessId=$($w.Id)" -ErrorAction SilentlyContinue | ForEach-Object { $_.ProcessId } })
    foreach ($w in $procs) {
        try { & (Join-Path $env:SystemRoot 'System32\taskkill.exe') /PID $w.Id /T /F 2>$null | Out-Null } catch { }
    }
    Get-Process MachinesWidget -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    foreach ($k in $kids) { Stop-Process -Id $k -Force -ErrorAction SilentlyContinue }
    # Ending can take several seconds; the exe stays locked until it has.
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Process MachinesWidget -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Start-Sleep -Milliseconds 500
}
# Puts the previous version back and restarts it, then stops the install with the reason (the HW widget's wording).
function Undo-Install([string]$why) {
    Write-Step 'X' $why 'Red'
    Stop-Widget
    if (Restore-OldExe $exe) {
        Remove-Item (Join-Path $dir 'closed.txt') -ErrorAction SilentlyContinue
        Start-Process -FilePath $exe -WorkingDirectory $dir
        Write-Host '   Your previous version was put back and restarted.'
    } else { Write-Host '   There was no previous version to put back.' }
    Write-Host "   Details: $(Join-Path $dir 'widget.log')"
    throw $why
}

# 1. Build next to the installed exe: a failed build leaves the installed widget running as it was.
Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue
& $csc /nologo /codepage:65001 /optimize+ /target:winexe "/out:$new" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Management.dll $src
if ($LASTEXITCODE -ne 0) { Write-Step 'X' 'Build failed; the installed version was not changed. The compiler errors are above.' 'Red'; throw 'Build failed' }
Write-Step 'OK' "Built $new" 'Green'

# 2. The self-test gate: offline checks of the new build; a failure leaves the installed version alone.
if (-not (Invoke-SelfTest $new $report)) {
    Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue
    Write-Step 'X' "Self-test failed; the installed version was not changed. Details: $report" 'Red'
    throw 'Self-test failed'
}
Write-Step 'OK' "Self-test passed ($((Get-Content -LiteralPath $report -Encoding UTF8 | Select-Object -Last 1)))" 'Green'

# 3. Keep the installed exe as the way back, stop it and move the new one in.
$null = Backup-Exe $exe
Stop-Widget
Remove-Item (Join-Path $dir 'closed.txt'), (Join-Path $dir 'running.txt') -ErrorAction SilentlyContinue
if (-not (Install-NewExe $new $exe)) {
    # The scheduled task may have started the old exe again in the meantime: stop it and try once more.
    Stop-Widget
    if (-not (Install-NewExe $new $exe)) { Undo-Install "Could not replace $exe (it stayed locked)" }
}
Write-Step 'OK' "Installed $exe" 'Green'

# The widget's Uninstall menu item runs this copy (the repo folder may be gone or moved).
Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') (Join-Path $dir 'uninstall.ps1') -Force
# ...and turns the release check off with this copy of the updater.
$updater = Join-Path $PSScriptRoot 'widget-release-update.ps1'
if (Test-Path -LiteralPath $updater) { Copy-Item $updater (Join-Path $dir 'widget-release-update.ps1') -Force }

$task = 'Machines Widget'
try {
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
      -Description 'Taskbar pill: the state of the machines in config.json. Restarts the widget if it is not running.' -Force | Out-Null
    Write-Step 'OK' "Scheduled task '$task' (at sign-in and every 5 minutes)" 'Green'
    Start-ScheduledTask -TaskName $task
} catch {
    Undo-Install "Could not register or start scheduled task '$task': $($_.Exception.Message)"
}
Start-Sleep -Seconds 2
# Right after the old copy is stopped, Task Scheduler may still count it as running and ignore the start (IgnoreNew);
# start the exe itself then (its mutex keeps it to one copy).
if (-not (Get-Process MachinesWidget -ErrorAction SilentlyContinue)) {
    Start-Process -FilePath $exe -WorkingDirectory $dir
    Start-Sleep -Seconds 2
}
if (-not (Get-Process MachinesWidget -ErrorAction SilentlyContinue)) { Undo-Install 'Installed, but the widget is not running' }
# A start usually reports in within 2 s, but once took about 40 s on the owner's PC (cause not found): wait up to 90 s.
$deadline = (Get-Date).AddSeconds(90)
while (-not (Test-Path (Join-Path $dir 'running.txt')) -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 1 }
if (-not (Test-Path (Join-Path $dir 'running.txt'))) { Undo-Install 'Running, but the widget did not report in within 90 s (no running.txt)' }
# The new version runs and reported in: the kept copy is no longer needed.
Remove-OldExe $exe
Write-Step 'OK' 'The widget is running; its first check takes up to 30 seconds' 'Green'
Write-Host "   State: $(Join-Path $dir 'status.json')"
Write-Host "   Log:   $(Join-Path $dir 'widget.log')"

# 4. The hourly release check, only after a good install. A failure is a note: the widget is installed.
# From an app sandbox this runs in the Task Scheduler re-run above, outside it.
if ($sandboxed) {
    Write-Step '!' 'Hourly release check not turned on: this shell runs inside an app sandbox. Run Install Machines Widget.cmd from Explorer once to turn it on.' 'Yellow'
} else {
    $ru = Register-ReleaseUpdate -Updater $updater -SourceDir $PSScriptRoot
    if ($ru.Ok) { Write-Step 'OK' "Hourly release check is on, the first in 1 hour (task '$ReleaseUpdateTask')" 'Green' }
    else { Write-Step '!' ('Hourly release check not turned on (exit {0}, {1} tries): {2}' -f $ru.Code, $ru.Tries, $ru.Why) 'Yellow' }
}
if ($TaskLog) { Write-Host 'INSTALLER-EXIT:0'; try { Stop-Transcript | Out-Null } catch { } }

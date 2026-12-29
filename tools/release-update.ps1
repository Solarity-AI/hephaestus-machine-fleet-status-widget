# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# The hourly release check: install.ps1 calls Register-ReleaseUpdate after a good install, which runs
# widget-release-update.ps1 -Register (the same file in every Solarity widget repo). That adds the per-user task
# "Machines Widget release update"; every hour, from 1 hour after the install, it installs a newer GitHub release with
# install.ps1 from the release zip (a missed check runs when the PC is back).
# A failure is a note, never a failed install. Dot-sourced by install.ps1; tests/run-tests.ps1 (section install) runs
# it against stub updaters and a scratch folder (SOLARITY_WIDGET_UPDATE_HOME, SOLARITY_WIDGET_UPDATE_NO_TASK=1).
# Inside an app sandbox (Test-AppDataRedirected) install.ps1 re-runs itself once outside it with Invoke-OutsideSandbox,
# so the release check is turned on there too (#161).

$ReleaseUpdateWidget = 'Machines Widget'
$ReleaseUpdateTask = "$ReleaseUpdateWidget release update"

# True when this process sees a private, app-redirected %LOCALAPPDATA% (run from inside an MSIX app such as the Claude
# desktop app): the updater's copy would land in the app's private folder, where the hourly task cannot find it.
function Test-AppDataRedirected {
    $name = '.machines-widget-probe-' + [Guid]::NewGuid().ToString('N')
    $probe = Join-Path $env:LOCALAPPDATA $name
    try {
        [IO.File]::WriteAllText($probe, 'probe')
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -ErrorAction SilentlyContinue |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName "LocalCache\Local\$name") })
        return ($hits.Count -gt 0)
    } catch { return $false }
    finally { Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue }
}

# Runs the updater's -Register. Retries up to $Tries times, $PauseMs apart, only when it failed on a locked file
# (IOException: right after an install a file can still be held for a moment, pantheon-ai-weekly-usage-widgets#418).
# Returns @{ Ok; Code; Tries; Why } and never throws.
function Register-ReleaseUpdate {
    param(
        [string]$Updater,
        [string]$SourceDir,
        [string]$PsExe = (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'),
        [int]$Tries = 3,
        [int]$PauseMs = 2000
    )
    $ErrorActionPreference = 'Continue'   # the updater's messages on stderr must not stop the installer
    if (-not (Test-Path -LiteralPath $Updater -PathType Leaf)) {
        return [pscustomobject]@{ Ok = $false; Code = -1; Tries = 0; Why = "$(Split-Path -Leaf $Updater) is missing next to install.ps1" }
    }
    $code = 1; $out = @(); $try = 0
    while ($try -lt $Tries) {
        $try++
        try {
            $out = @(& $PsExe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $Updater -Register -Widget $ReleaseUpdateWidget `
                -Repo 'Solarity-AI/hephaestus-machine-fleet-status-widget' -Asset 'machines-widget.zip' -Installer 'install.ps1' -SourceDir $SourceDir 2>&1)
            $code = $LASTEXITCODE
        } catch { $out = @($_.Exception.Message); $code = 1 }
        if ($code -eq 0) { return [pscustomobject]@{ Ok = $true; Code = 0; Tries = $try; Why = '' } }
        $text = ($out | ForEach-Object { "$_" }) -join "`n"
        if ($text -notmatch 'IOException|being used by another process') { break }
        if ($try -lt $Tries) { Start-Sleep -Milliseconds $PauseMs }
    }
    $why = $out | ForEach-Object { "$_".Trim() } | Where-Object { $_ } | Select-Object -Last 1
    return [pscustomobject]@{ Ok = $false; Code = $code; Tries = $try; Why = [string]$why }
}

# Reads a file another process still writes (the task run's transcript): FileShare.ReadWrite, '' when unreadable.
function Read-SharedText([string]$Path) {
    try {
        $fs = New-Object IO.FileStream($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
        try { return (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
    } catch { return '' }
}

# Re-runs $Installer once outside an app sandbox (#161): through a temporary per-user Task Scheduler task (runs as the
# signed-in user, no admin), with -TaskLog $Log. The run writes a transcript to $Log that ends with INSTALLER-EXIT:<code>;
# this waits up to $TimeoutSec for it, prints the run's own lines, removes the task and returns that exit code (1 when
# it started but never finished). It returns -1 when the run never started (the task could not be made, or no log
# within $StartSec): install.ps1 then installs in the sandbox as before, without the release check, so a failure here
# is never a failed install. -NoTask starts a hidden process instead of the task (the tests).
function Invoke-OutsideSandbox {
    param(
        [string]$Installer,
        [string]$Log,
        [string]$PsExe = (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'),
        [int]$TimeoutSec = 300,
        [int]$StartSec = 30,
        [int]$PollMs = 800,
        [switch]$NoTask
    )
    Remove-Item -LiteralPath $Log -Force -ErrorAction SilentlyContinue
    # A log an earlier run still holds open cannot be removed, and its old INSTALLER-EXIT would be read as this run's:
    # write this run's log next to it under a new name then.
    if (Test-Path -LiteralPath $Log) {
        $Log = Join-Path (Split-Path -Parent $Log) ('{0}-{1}{2}' -f [IO.Path]::GetFileNameWithoutExtension($Log), [Guid]::NewGuid().ToString('N').Substring(0, 8), [IO.Path]::GetExtension($Log))
    }
    $argLine = '-NoProfile -ExecutionPolicy Bypass -File "{0}" -TaskLog "{1}"' -f $Installer, $Log
    $workDir = Split-Path -Parent $Installer
    $task = 'Machines Widget installer ' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $code = $null
    $proc = $null
    try {
        if ($NoTask) {
            $proc = Start-Process -FilePath $PsExe -ArgumentList $argLine -WorkingDirectory $workDir -WindowStyle Hidden -PassThru
        } else {
            $action = New-ScheduledTaskAction -Execute $PsExe -Argument $argLine -WorkingDirectory $workDir
            $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
            $null = Register-ScheduledTask -TaskName $task -Action $action -Settings $settings -Force `
                -Description 'Temporary: installs the Machines widget outside an app sandbox. Removed automatically.'
            Start-ScheduledTask -TaskName $task
        }
        $began = [DateTime]::UtcNow
        $deadline = $began.AddSeconds($TimeoutSec)
        while ([DateTime]::UtcNow -lt $deadline -and $null -eq $code) {
            Start-Sleep -Milliseconds $PollMs
            if (-not (Test-Path -LiteralPath $Log) -and ([DateTime]::UtcNow - $began).TotalSeconds -ge $StartSec) {
                if (-not $NoTask) { try { Stop-ScheduledTask -TaskName $task -ErrorAction Stop } catch { } }
                Write-Host "! The installer run through Task Scheduler did not start within $StartSec s." -ForegroundColor Yellow
                return -1
            }
            $m = [regex]::Match((Read-SharedText $Log), '(?m)^INSTALLER-EXIT:(\d+)\r?$')
            if ($m.Success) { $code = [int]$m.Groups[1].Value }
        }
    } catch {
        Write-Host "! Could not run the installer through Task Scheduler: $($_.Exception.Message)" -ForegroundColor Yellow
        return -1
    } finally {
        if ($NoTask) {
            if ($null -eq $code -and $proc -and -not $proc.HasExited) { try { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue } catch { } }
        } else {
            if ($null -eq $code) { try { Stop-ScheduledTask -TaskName $task -ErrorAction Stop } catch { } }
            try { Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction Stop } catch { }
        }
    }
    # The transcript: header between star lines 1 and 2, the run's own output after line 2, the footer after line 3.
    $stars = 0
    foreach ($l in ((Read-SharedText $Log) -split "`r?`n")) {
        if ($l -match '^\*{10}') { $stars++; continue }
        if ($stars -eq 2 -and $l -notmatch '^(Transcript started|INSTALLER-EXIT:|PS>)') { Write-Host $l }
    }
    if ($null -eq $code) {
        Write-Host "X The installer run through Task Scheduler did not finish within $TimeoutSec s. Its log: $Log" -ForegroundColor Red
        return 1
    }
    return $code
}

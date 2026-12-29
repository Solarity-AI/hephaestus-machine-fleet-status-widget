# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# The installer's safe swap, as in the HW widget's installer: the new exe is built next to the installed one, the
# installed one is kept as MachinesWidget.old.exe until the new one has passed its self-test and reported in, and a
# failure puts the old one back. Dot-sourced by install.ps1; tests/run-tests.ps1 (section install) runs these
# functions in a scratch folder. Nothing here stops a process or touches the scheduled task.

function Get-OldExePath([string]$Exe) { return [IO.Path]::ChangeExtension($Exe, '.old.exe') }

# Runs "<exe> --selftest <report>" and passes only when it exits 0 and its last line is "N passed, 0 failed".
# The old report is deleted first, so a stale one can never pass a build that wrote nothing.
function Invoke-SelfTest([string]$Exe, [string]$Report, [int]$TimeoutSec = 120) {
    Remove-Item -LiteralPath $Report -Force -ErrorAction SilentlyContinue
    try {
        $p = Start-Process -FilePath $Exe -ArgumentList @('--selftest', "`"$Report`"") -PassThru -WindowStyle Hidden
        if (-not $p.WaitForExit($TimeoutSec * 1000)) { try { & (Join-Path $env:SystemRoot 'System32\taskkill.exe') /PID $p.Id /T /F 2>$null | Out-Null } catch { }; try { $p.Kill() } catch { }; return $false }
        if ($p.ExitCode -ne 0) { return $false }
    } catch { return $false }
    if (-not (Test-Path -LiteralPath $Report)) { return $false }
    $last = @(Get-Content -LiteralPath $Report -Encoding UTF8 | Where-Object { $_.Trim() -ne '' }) | Select-Object -Last 1
    return ([string]$last).Trim() -match '^[1-9]\d* passed, 0 failed$'
}

# Keeps a copy of the installed exe as the way back. Returns $false when there is none (a first install).
function Backup-Exe([string]$Exe) {
    $old = Get-OldExePath $Exe
    Remove-Item -LiteralPath $old -Force -ErrorAction SilentlyContinue
    if (-not (Test-Path -LiteralPath $Exe)) { return $false }
    Copy-Item -LiteralPath $Exe -Destination $old -Force
    return $true
}

# Moves the new build over the installed exe. Windows keeps an exe locked for a moment after its process ended, so
# it tries a few times.
function Install-NewExe([string]$New, [string]$Exe, [int]$Tries = 10) {
    for ($i = 1; $i -le $Tries; $i++) {
        try { Move-Item -LiteralPath $New -Destination $Exe -Force; return $true } catch { Start-Sleep -Milliseconds 500 }
    }
    return $false
}

# Puts the kept copy back. Returns $false when there was none to put back.
function Restore-OldExe([string]$Exe, [int]$Tries = 10) {
    $old = Get-OldExePath $Exe
    if (-not (Test-Path -LiteralPath $old)) { return $false }
    for ($i = 1; $i -le $Tries; $i++) {
        try { Move-Item -LiteralPath $old -Destination $Exe -Force; return $true } catch { Start-Sleep -Milliseconds 500 }
    }
    return $false
}

# The new version passed: the kept copy goes.
function Remove-OldExe([string]$Exe) { Remove-Item -LiteralPath (Get-OldExePath $Exe) -Force -ErrorAction SilentlyContinue }

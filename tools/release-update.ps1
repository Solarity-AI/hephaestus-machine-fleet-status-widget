# The daily 00:00 release check: install.ps1 calls Register-ReleaseUpdate after a good install, which runs
# widget-release-update.ps1 -Register (the same file in every Solarity widget repo). That adds the per-user task
# "Machines Widget release update"; each night it installs a newer GitHub release with install.ps1 from the release zip.
# A failure is a note, never a failed install. Dot-sourced by install.ps1; tests/run-tests.ps1 (section install) runs
# it against stub updaters and a scratch folder (SOLARITY_WIDGET_UPDATE_HOME, SOLARITY_WIDGET_UPDATE_NO_TASK=1).

$ReleaseUpdateWidget = 'Machines Widget'
$ReleaseUpdateTask = "$ReleaseUpdateWidget release update"

# True when this process sees a private, app-redirected %LOCALAPPDATA% (run from inside an MSIX app such as the Claude
# desktop app): the updater's copy would land in the app's private folder, where the nightly task cannot find it.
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

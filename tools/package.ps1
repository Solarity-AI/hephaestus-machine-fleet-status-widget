# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use

<#
.SYNOPSIS
    Builds the release download in dist\ and checks that the version is the same everywhere.
.DESCRIPTION
    dist\machines-widget.zip    the widget's source, its installer and uninstaller, "Install Machines Widget.cmd",
                                the hourly release updater (widget-release-update.ps1),
                                the README, CHANGELOG and LICENSE (the installer builds the exe on the PC itself)
    dist\SHA256SUMS.txt         the zip's checksum
    dist\release-notes.md       this version's section of CHANGELOG.md

    The same steps as the AI usage widgets' tools\package.ps1. The version comes from Program.Version in
    src\MachinesWidget.cs. It must match the newest version heading in CHANGELOG.md (## Unreleased is skipped) and,
    when -Version is given (the release tag without its "v"; releases are made by hand, see
    .claude\skills\release-machines-widget\SKILL.md), that value too.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\package.ps1 -Version 1.1.0
#>
param([string]$Version, [string]$Dist)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$dist = $(if ($Dist) { $Dist } else { Join-Path $root 'dist' })

$widgetSrc = [IO.File]::ReadAllText((Join-Path $root 'src\MachinesWidget.cs'))
$m = [regex]::Match($widgetSrc, 'public const string Version = "([0-9]+\.[0-9]+\.[0-9]+)";')
if (-not $m.Success) { throw 'No Program.Version found in src\MachinesWidget.cs' }
$ver = $m.Groups[1].Value
$changelog = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
$h = [regex]::Match($changelog, '(?m)^## \[?([0-9]+\.[0-9]+\.[0-9]+)\]?')
if (-not $h.Success -or $h.Groups[1].Value -ne $ver) { throw "CHANGELOG.md's newest entry ($($h.Groups[1].Value)) is not the widget version ($ver)" }
if ($Version -and $Version -ne $ver) { throw "Tag version $Version does not match the widget version $ver" }

# This version's notes: from its heading to the next "## " heading.
$start = $h.Index + $h.Length
$next = [regex]::Match($changelog.Substring($start), '(?m)^## ')
$notes = $(if ($next.Success) { $changelog.Substring($start, $next.Index) } else { $changelog.Substring($start) })
$notes = ($notes -replace '^[^\n]*\n', '').Trim()

if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
[void](New-Item -ItemType Directory -Path $dist)
$files = @('src/MachinesWidget.cs', 'src/WidgetStrip.cs', 'install.ps1', 'uninstall.ps1', 'tools/install-swap.ps1',
           'tools/release-update.ps1', 'widget-release-update.ps1',
           'Install Machines Widget.cmd', 'CHANGELOG.md', 'LICENSE')
foreach ($f in $files) { if (-not (Test-Path -LiteralPath (Join-Path $root $f))) { throw "Missing $f" } }

function ConvertTo-ZipReadme([string]$Text, [string]$Version) {
    # The zip has no docs\ folder: point the README's relative links and images at this release on GitHub.
    $repo = 'Solarity-AI/hephaestus-machine-fleet-status-widget'
    $isLocal = { param($u) $u -and $u -notmatch '^(?:[a-z][a-z0-9+.-]*:|#|/)' }
    $rewrite = { param($u, [bool]$forceRaw)
        $u = $u -replace '^\./', ''
        $hash = ''; $hi = $u.IndexOf('#'); if ($hi -ge 0) { $hash = $u.Substring($hi); $u = $u.Substring(0, $hi) }
        $raw = ($forceRaw -or ($u -replace '\?.*$', '') -match '\.(png|jpe?g|gif|svg|webp)$') -and $u -notmatch '[?&]raw='
        $sep = $(if ($u.IndexOf('?') -ge 0) { '&' } else { '?' })
        $suffix = $(if ($raw) { "${sep}raw=true" } else { '' })
        return "https://github.com/$repo/blob/v$Version/$u$suffix$hash"
    }
    $Text = [regex]::Replace($Text, '(src|href)="([^"]+)"', { param($m)
        $u = $m.Groups[2].Value
        if (-not (& $isLocal $u)) { return $m.Value }
        return '{0}="{1}"' -f $m.Groups[1].Value, (& $rewrite $u ($m.Groups[1].Value -eq 'src')) })
    $Text = [regex]::Replace($Text, '\]\(([^)\s]+)\)', { param($m)
        $u = $m.Groups[1].Value
        if (-not (& $isLocal $u)) { return $m.Value }
        return '](' + (& $rewrite $u $false) + ')' })
    return $Text
}

# Entries use forward slashes and sit at the zip's root, so "Extract All" gives a folder holding the installer.
$zipPath = Join-Path $dist 'machines-widget.zip'
$zip = [IO.Compression.ZipFile]::Open($zipPath, 'Create')
try {
    foreach ($f in $files) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $root $f), $f, 'Optimal') }
    $entry = $zip.CreateEntry('README.md', 'Optimal')
    $w = New-Object IO.StreamWriter($entry.Open(), (New-Object Text.UTF8Encoding($false)))
    try { $w.Write((ConvertTo-ZipReadme ([IO.File]::ReadAllText((Join-Path $root 'README.md'))) $ver)) } finally { $w.Dispose() }
} finally { $zip.Dispose() }

$sums = Get-ChildItem -LiteralPath $dist -Filter *.zip | Sort-Object Name | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), (New-Object Text.UTF8Encoding($false)))
$verify = "Verify the download in PowerShell: ``Get-FileHash .\machines-widget.zip`` and compare with ``SHA256SUMS.txt``."
[IO.File]::WriteAllText((Join-Path $dist 'release-notes.md'), ($notes + "`n`n" + $verify + "`n"), (New-Object Text.UTF8Encoding($false)))

"Packaged version $ver into ${dist}:"
Get-ChildItem -LiteralPath $dist | ForEach-Object { '  {0,-24} {1,8:N0} bytes' -f $_.Name, $_.Length }

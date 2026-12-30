# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Local test: builds the widget into tests\out (ignored by git) with Windows' own C# compiler, runs its 6 test modes
# (--test-plan, --test-levels, --test-probe, --test-ux, --test-strip, --render-sample) on the synthetic fixtures, and
# compares with the expected results; then checks the installer's self-test gate and safe swap (tools\install-swap.ps1)
# in a scratch folder, the release updater's shared test (tests\widget-release-update-test.ps1) and the release zip
# (tools\package.ps1). None of them touches the network.
# Run:  powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1
# One section while you work (the full run is still the check before a pull request):
#       powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1 -Only levels
#       (plan, levels, probe, ux, strip, render, install, package, agents; several as -Only plan,ux)
# The install section has 2 parts that also run alone (-Only install/swap or install/updater). For a pull request,
# tests/pick-tests.mjs picks the names: it holds which file each of them reads, so keep it in step with this file.
param([string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$sections = 'plan', 'levels', 'probe', 'ux', 'strip', 'render', 'install', 'package', 'agents'
$parts = 'install/swap', 'install/updater'
# powershell -File passes "-Only plan,ux" as 1 string: split it here.
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' })
foreach ($s in $Only) {
    if (($sections + $parts) -notcontains $s) { Write-Host "X unknown section '$s': use $(($sections + $parts) -join ', ')" -ForegroundColor Red; exit 1 }
}
function Test-Section([string]$name) { return $Only.Count -eq 0 -or $Only -contains $name -or $Only -contains ($name -split '/')[0] }

$root = Split-Path $PSScriptRoot -Parent
$fx = Join-Path $PSScriptRoot 'fixtures'
$out = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force $out | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $out 'MachinesWidget-test.exe'
& $csc /nologo /codepage:65001 /optimize+ /target:winexe "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Management.dll (Join-Path $root 'src\MachinesWidget.cs') (Join-Path $root 'src\WidgetStrip.cs')
if ($LASTEXITCODE -ne 0) { Write-Host 'X build failed' -ForegroundColor Red; exit 1 }

$fail = 0
function Write-Result([bool]$ok, [string]$name, [string]$detail) {
    if ($ok) { Write-Host "  OK    $name" -ForegroundColor Green }
    else { Write-Host "  FAIL  $name  $detail" -ForegroundColor Red; $script:fail++ }
}

if (Test-Section 'plan') {
    Write-Host ''
    Write-Host 'Plan replay' -ForegroundColor Cyan
    foreach ($f in Get-ChildItem $fx -Filter 'plan-*.jsonl') {
        $res = Join-Path $out ($f.BaseName + '.txt')
        $p = Start-Process -FilePath $exe -ArgumentList @('--test-plan', "`"$($f.FullName)`"", "`"$res`"") -Wait -PassThru -WindowStyle Hidden
        $want = (Get-Content (Join-Path $fx ($f.BaseName + '.expected')) -Encoding UTF8) -join "`n"
        $got = if (Test-Path $res) { (Get-Content $res -Encoding UTF8) -join "`n" } else { '(no output)' }
        Write-Result ($p.ExitCode -eq 0 -and $got -eq $want) $f.BaseName ("`n    want: " + ($want -replace "`n", ' | ') + "`n    got:  " + ($got -replace "`n", ' | '))
    }
}

if (Test-Section 'levels') {
    Write-Host ''
    Write-Host 'Colour rules' -ForegroundColor Cyan
    $cases = Join-Path $fx 'levels.txt'
    $res = Join-Path $out 'levels.txt'
    $p = Start-Process -FilePath $exe -ArgumentList @('--test-levels', "`"$cases`"", "`"$res`"") -Wait -PassThru -WindowStyle Hidden
    $got = @{}
    if (Test-Path $res) { foreach ($l in Get-Content $res -Encoding UTF8) { $kv = $l -split ' => '; if ($kv.Count -eq 2) { $got[$kv[0].Trim()] = $kv[1].Trim() } } }
    foreach ($l in Get-Content $cases -Encoding UTF8) {
        $t = $l.Trim()
        if ($t -eq '' -or $t.StartsWith('#')) { continue }
        $name = ($t -split ';')[0].Trim()
        $want = ($t -split '=>')[1].Trim()
        Write-Result ($got[$name] -eq $want) "$name => $want" "(got $($got[$name]))"
    }
}

if (Test-Section 'probe') {
    Write-Host ''
    Write-Host 'SSH reachability and Windows probe size' -ForegroundColor Cyan
    $res = Join-Path $out 'probe.txt'
    $p = Start-Process -FilePath $exe -ArgumentList @('--test-probe', "`"$res`"") -Wait -PassThru -WindowStyle Hidden
    $lens = if (Test-Path $res) { @(Get-Content $res -Encoding UTF8 | Where-Object { $_ -match '^\S+ \d+$' }) } else { @() }
    Write-Result ($lens.Count -eq 5) 'probe lengths written' "(got $($lens.Count) lines)"
    $reach = if (Test-Path $res) { Get-Content $res -Encoding UTF8 | Where-Object { $_ -like 'reachability *' } }
    Write-Result ($p.ExitCode -eq 0 -and $reach -eq 'reachability passed') 'SSH replies survive a slow sign-in check' "$reach"
    $feed = if (Test-Path $res) { Get-Content $res -Encoding UTF8 | Where-Object { $_ -like 'plan feed *' } }
    Write-Result ($feed -eq 'plan feed passed') 'the plan feed is read inside a probe, and the last one stays while its machine does not answer' "$feed"
    $hard = if (Test-Path $res) { Get-Content $res -Encoding UTF8 | Where-Object { $_ -like 'hardware *' } }
    Write-Result ($hard -eq 'hardware passed') 'the check reads CPU, memory, disk, power and uptime on Windows, Mac and Linux, and a fresh heartbeat wins' "$hard"
    $bridge = if (Test-Path $res) { Get-Content $res -Encoding UTF8 | Where-Object { $_ -like 'bridge *' } }
    Write-Result ($bridge -eq 'bridge passed') 'a tablet is read through a made-up debug bridge, and what was not read stays empty' "$bridge"
    # The remote cmd.exe allows 8191 characters, including its own `cmd.exe /c "..."` around the command.
    foreach ($l in $lens) { $kv = $l -split ' '; Write-Result ([int]$kv[1] -le 8000) "$($kv[0]) command $($kv[1]) characters <= 8000" '' }
}

if (Test-Section 'ux') {
    Write-Host ''
    Write-Host 'Card and menu' -ForegroundColor Cyan
    $res = Join-Path $out 'ux.txt'
    $p = Start-Process -FilePath $exe -ArgumentList @('--test-ux', "`"$res`"") -Wait -PassThru -WindowStyle Hidden
    $want = (Get-Content (Join-Path $fx 'ux.expected') -Encoding UTF8) -join "`n"
    $got = if (Test-Path $res) { (Get-Content $res -Encoding UTF8) -join "`n" } else { '(no output)' }
    # The fixture gives exact {{Variable Display|Segoe UI}} values. Select 1 column for
    # the entire snapshot using the font the widget actually chose for its pill.
    $column = if ($got.StartsWith("pill font: Segoe UI`n")) { '$2' } else { '$1' }
    $want = $want -creplace '\{\{([^|}\n]+)\|([^|}\n]+)\}\}', $column
    Write-Result ($p.ExitCode -eq 0 -and $got -eq $want) 'focused card rows, footer, menu and pill cells match ux.expected' ("`n    diff: " + ((Compare-Object ($want -split "`n") ($got -split "`n") | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject }) -join ' | '))
    # --save-score-token as the owner runs it (a token piped in), to a test file: saved encrypted, a bad one refused.
    $tok = Join-Path $out 'score-token-test.dat'
    Remove-Item -LiteralPath $tok -ErrorAction SilentlyContinue
    $said = 'fake-score-token-0123456789abcdef' | & $exe --save-score-token $tok | Out-String; $rc = $LASTEXITCODE
    $clear = (Test-Path $tok) -and ([IO.File]::ReadAllText($tok) -match 'fake-score-token')
    $bad = 'two words' | & $exe --save-score-token $tok | Out-String; $rcBad = $LASTEXITCODE
    Write-Result ($rc -eq 0 -and $said -match 'score token saved' -and (Test-Path $tok) -and -not $clear -and $rcBad -eq 1 -and $bad -match 'nothing saved') '--save-score-token saves a piped token encrypted and refuses a bad one' "(exit $rc, said '$($said.Trim())', in clear $clear, bad exit $rcBad)"
    Remove-Item -LiteralPath $tok -ErrorAction SilentlyContinue
    # The offline notification's script for names and errors with typographic quotes or control characters: it parses,
    # carries no expression built from the text, and its notification XML decodes back with the text in it. Parsed only,
    # never run (no notification appears).
    $toastBad = @()
    for ($i = 1; $i -le 4; $i++) {
        $sp = Join-Path $out "toast-script-$i.ps1"
        if (-not (Test-Path $sp)) { $toastBad += "$i missing"; continue }
        $tk = $null; $pe = $null
        $ast = [System.Management.Automation.Language.Parser]::ParseInput([IO.File]::ReadAllText($sp), [ref]$tk, [ref]$pe)
        if ($pe.Count -gt 0) { $toastBad += "$i parse errors: $($pe[0].Message)"; continue }
        $built = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.SubExpressionAst] -or $n -is [System.Management.Automation.Language.ExpandableStringExpressionAst] }, $true))
        if ($built.Count -gt 0) { $toastBad += "$i has $($built.Count) built expressions"; continue }
        $b64 = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.StringConstantExpressionAst] -and $n.Value -match '^[A-Za-z0-9+/]{40,}={0,2}$' }, $true))
        if ($b64.Count -ne 1) { $toastBad += "$i has no encoded notification"; continue }
        try { $xd = New-Object System.Xml.XmlDocument; $xd.LoadXml([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b64[0].Value))) }
        catch { $toastBad += "$i XML does not load"; continue }
        if ($xd.SelectSingleNode('//text[1]').InnerText -notmatch 'is offline$') { $toastBad += "$i title lost" }
    }
    Write-Result ($toastBad.Count -eq 0) 'offline notification script parses for names and errors with typographic quotes or control characters' "(got: $($toastBad -join '; '))"
    # Text cut to a fixed length goes through Text.Head/Text.Cut, which never keep half of an emoji (#165): a bare
    # Substring(0, <number>) of 2 or 3 digits would bring the split back.
    $srcText = [IO.File]::ReadAllLines((Join-Path $root 'src\MachinesWidget.cs'))
    $rawCuts = @(for ($i = 0; $i -lt $srcText.Count; $i++) { if ($srcText[$i] -match '\.Substring\(0, \d{2,3}\)') { 'line ' + ($i + 1) } })
    Write-Result ($rawCuts.Count -eq 0) 'text cuts keep emoji whole (no bare Substring(0, n) cut)' "(found: $($rawCuts -join ', '))"
    # Times read from JSON go through J.Time, which reads a time without a zone as UTC: a bare DateTime(Offset).Parse
    # read it in this PC's zone and compared heartbeat times as text.
    $rawTimes = @(for ($i = 0; $i -lt $srcText.Count; $i++) { if ($srcText[$i] -match 'DateTime(Offset)?\.(Try)?Parse\(' -and $srcText[$i] -notmatch 'DateTimeStyles\.AssumeUniversal') { 'line ' + ($i + 1) } })
    Write-Result ($rawTimes.Count -eq 0) 'JSON times are parsed only by J.Time (a time without a zone is UTC)' "(found: $($rawTimes -join ', '))"
    # PowerShell terminates '...' at typographic single quotes too, so dynamic text goes in as base64, never Replace("'", "''").
    $psQuotes = @(for ($i = 0; $i -lt $srcText.Count; $i++) { if ($srcText[$i] -match '\.Replace\("''", "''''"\)' -and $srcText[$i] -notmatch 'static string Lit\(') { 'line ' + ($i + 1) } })
    Write-Result ($psQuotes.Count -eq 0) 'no dynamic PowerShell single-quoted string uses Replace("''", "''''")' "(found: $($psQuotes -join ', '))"
}

if (Test-Section 'strip') {
    Write-Host ''
    Write-Host 'Widget strip placement' -ForegroundColor Cyan
    $res = Join-Path $out 'strip.txt'
    $p = Start-Process -FilePath $exe -ArgumentList @('--test-strip', "`"$res`"") -Wait -PassThru -WindowStyle Hidden
    $want = (Get-Content (Join-Path $fx 'strip.expected') -Encoding UTF8) -join "`n"
    $got = if (Test-Path $res) { (Get-Content $res -Encoding UTF8) -join "`n" } else { '(no output)' }
    Write-Result ($p.ExitCode -eq 0 -and $got -eq $want) 'pill in the strip, taskbar fallback, card side and shell surfaces match strip.expected' ("`n    diff: " + ((Compare-Object ($want -split "`n") ($got -split "`n") | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject }) -join ' | '))
}

if (Test-Section 'render') {
    Write-Host ''
    Write-Host 'Sample render' -ForegroundColor Cyan
    # --render-sample draws the pill, card and menu from fixed sample data with every state; no network.
    Add-Type -AssemblyName System.Drawing
    $dir = Join-Path $out 'render'
    if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    $p = Start-Process -FilePath $exe -ArgumentList @('--render-sample', "`"$dir`"") -Wait -PassThru -WindowStyle Hidden
    Write-Result ($p.ExitCode -eq 0) 'render-sample exits 0' "(exit $($p.ExitCode))"
    # Each view: scale, the taskbar height in pixels (48 DIP) and the card's size from the full-screen rule: exactly the
    # work area (1536 x 872 DIP laptop at 125 %, 2560 x 1352 DIP monitor at 100 %); the extended view the
    # window under the strip: 1920 x 1080 and 2560 x 1387 px, exactly, so it needs no scroll bar.
    foreach ($v in @(@{ n = 'laptop'; s = 1.25; bar = 60; w = 1920; h = 1090; view = 1080 }, @{ n = 'monitor'; s = 1.0; bar = 48; w = 2560; h = 1352; view = 1387 })) {
        foreach ($t in 'dark', 'light') {
            foreach ($k in 'pill', 'pill-hover', 'card', 'details') {
                $f = Join-Path $dir "$k-$($v.n)-$t.png"
                if (-not (Test-Path $f)) { Write-Result $false "$k-$($v.n)-$t.png written" ''; continue }
                $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
                if ($k -eq 'card') { Write-Result ($h -eq $v.h -and $w -eq $v.w) "$k-$($v.n)-$t ${w}x$h is exactly $($v.w)x$($v.h) px (the whole work area)" '' }
                elseif ($k -eq 'details') { Write-Result ($w -eq $v.w -and $h -eq $v.view) "$k-$($v.n)-$t ${w}x$h fills its window exactly ($($v.w)x$($v.view), no scroll bar)" '' }
                else { Write-Result ($h -le $v.bar -and $w -le [int](200 * $v.s)) "$k-$($v.n)-$t ${w}x$h fits the taskbar" '' }
            }
        }
    }
    foreach ($n in 'first-run-pill-laptop-dark', 'first-run-card-laptop-dark', 'squeezed-card-laptop-dark', 'menu-laptop-dark', 'menu-monitor-light',
                   'details-5-laptop-dark', 'details-5-monitor-dark', 'details-busy-laptop-dark', 'details-opened-laptop-dark', 'details-no-feed-laptop-dark', 'details-old-feed-laptop-dark', 'details-first-run-laptop-dark',
                   'details-score-laptop-dark', 'details-score-monitor-dark') {
        Write-Result (Test-Path (Join-Path $dir "$n.png")) "$n.png written" ''
    }
    # 7 machines, a PC without a heartbeat and a tablet among them (issue 237): every picture, the pill inside the taskbar and
    # the card exactly as big as the work area, also on a 1920 x 1080 px screen at 150 %.
    foreach ($t in 'dark', 'light') {
        foreach ($v in @(@{ n = 'pill-100'; w = 280; h = 48 }, @{ n = 'pill-150'; w = 420; h = 72 }, @{ n = 'card-1920x1080-100'; w = 1920; h = 992; exact = $true }, @{ n = 'card-1920x1080-150'; w = 1920; h = 948; exact = $true },
                @{ n = 'card-2560x1440-100'; w = 2560; h = 1352; exact = $true }, @{ n = 'card-unread'; w = 1920; h = 992; exact = $true }, @{ n = 'details-100'; w = 2560; h = 1387; exact = $true }, @{ n = 'details-150' }, @{ n = 'details-unread' }, @{ n = 'tile-rhea' }, @{ n = 'tile-echo' })) {
            $f = Join-Path $dir "seven-$($v.n)-$t.png"
            if (-not (Test-Path $f)) { Write-Result $false "seven-$($v.n)-$t.png written" ''; continue }
            $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
            $fits = if ($v.exact) { $w -eq $v.w -and $h -eq $v.h } elseif ($v.w) { $w -le $v.w -and $h -le $v.h } else { $true }
            Write-Result $fits "seven-$($v.n)-$t ${w}x$h $(if ($v.w) { "$(if ($v.exact) { 'is' } else { 'fits' }) $($v.w)x$($v.h) px" } else { 'written' })" ''
        }
    }
    # Machines grouped from the 1 register (PC, tablet, phone and Not in the register, issue 232).
    foreach ($t in 'dark', 'light') {
        foreach ($v in @(@{ n = 'card-laptop'; w = 1920; h = 1090; exact = $true }, @{ n = 'card-1920x1080-150'; w = 1920; h = 948; exact = $true },
                @{ n = 'card-monitor'; w = 2560; h = 1352; exact = $true }, @{ n = 'details-laptop' }, @{ n = 'details-monitor' })) {
            $f = Join-Path $dir "grouped-$($v.n)-$t.png"
            if (-not (Test-Path $f)) { Write-Result $false "grouped-$($v.n)-$t.png written" ''; continue }
            $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
            $fits = if ($v.exact) { $w -eq $v.w -and $h -eq $v.h } else { $w -gt 0 -and $h -gt 0 }
            Write-Result $fits "grouped-$($v.n)-$t ${w}x$h $(if ($v.exact) { "is $($v.w)x$($v.h) px" } else { 'written' })" ''
        }
    }
    # The compact pill (state dots only) must be narrower than the full pill and still fit the taskbar; the card while
    # alerts are snoozed says so in its notice row.
    foreach ($v in @(@{ n = 'laptop'; s = 1.25; bar = 60 }, @{ n = 'monitor'; s = 1.0; bar = 48 })) {
        foreach ($t in 'dark', 'light') {
            $f = Join-Path $dir "compact-pill-$($v.n)-$t.png"; $full = Join-Path $dir "pill-$($v.n)-$t.png"
            if (-not (Test-Path $f) -or -not (Test-Path $full)) { Write-Result $false "compact-pill-$($v.n)-$t.png written" ''; continue }
            $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
            $img = [System.Drawing.Image]::FromFile($full); $fw = $img.Width; $img.Dispose()
            Write-Result ($h -le $v.bar -and $w -lt $fw) "compact-pill-$($v.n)-$t ${w}x$h fits the taskbar and is narrower than the full pill ($fw)" ''
        }
    }
    # The full-screen card at 100 % and 150 % on the laptop and the Dell, and the busy sample: the work area's width and
    # height.
    foreach ($c in @(@{ n = 'full-laptop-100'; w = 1536; max = 872 }, @{ n = 'full-laptop-150'; w = 2304; max = 1308 },
                     @{ n = 'full-dell-100'; w = 2560; max = 1352 }, @{ n = 'full-dell-150'; w = 3840; max = 2028 },
                     @{ n = 'heavy-laptop'; w = 1920; max = 1090 }, @{ n = 'heavy-monitor'; w = 2560; max = 1352 }, @{ n = 'narrow'; w = 1000; max = 1352 })) {
        foreach ($t in 'dark', 'light') {
            $f = Join-Path $dir "card-$($c.n)-$t.png"
            if (-not (Test-Path $f)) { Write-Result $false "card-$($c.n)-$t.png written" ''; continue }
            $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
            Write-Result ($w -eq $c.w -and $h -le $c.max) "card-$($c.n)-$t ${w}x$h is $($c.w) px wide and fits $($c.max) px" ''
        }
    }
    foreach ($n in 'snoozed-card-laptop-dark', 'snoozed-card-laptop-light') {
        Write-Result (Test-Path (Join-Path $dir "$n.png")) "$n.png written" ''
    }
    # Wave 3: the all-machines window (drawn while transparent and off screen) must show its rows, not a blank frame;
    # a 3-machine config.json gives a narrower pill than the sample 4.
    Add-Type -AssemblyName System.Drawing
    foreach ($n in 'all-machines', 'all-machines-filtered') {
        $f = Join-Path $dir "$n.png"
        if (-not (Test-Path $f)) { Write-Result $false "$n.png written" ''; continue }
        $bmp = New-Object System.Drawing.Bitmap $f
        try {
            # Count dark text pixels in the list area (below the filter bar, above the hint): a blank list has none.
            $dark = 0
            for ($y = 95; $y -lt [Math]::Min(170, $bmp.Height); $y += 2) { for ($x = 10; $x -lt [Math]::Min(1000, $bmp.Width); $x += 2) { $c = $bmp.GetPixel($x, $y); if (($c.R + $c.G + $c.B) -lt 450) { $dark++ } } }
            Write-Result ($dark -gt 200) "$n.png shows the list rows ($dark text pixels sampled)" ''
        } finally { $bmp.Dispose() }
    }
    $f = Join-Path $dir 'config-3-pill-laptop-dark.png'; $full = Join-Path $dir 'pill-laptop-dark.png'
    if ((Test-Path $f) -and (Test-Path $full)) {
        $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $img.Dispose()
        $img = [System.Drawing.Image]::FromFile($full); $fw = $img.Width; $img.Dispose()
        Write-Result ($w -lt $fw) "config-3-pill-laptop-dark is narrower than the 4-machine pill ($w < $fw)" ''
    } else { Write-Result $false 'config-3-pill-laptop-dark.png written' '' }
    Write-Result (Test-Path (Join-Path $dir 'config-3-card-laptop-dark.png')) 'config-3-card-laptop-dark.png written' ''
    $st = Get-Content (Join-Path $dir 'status.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Write-Result (($st.machines | Where-Object { $_.uptimeDailyPercent.Count -eq 15 }).Count -eq 4 -and $st.PSObject.Properties.Name -contains 'configError') 'status.json has 15 days of uptime per machine and configError' ''
}

if ((Test-Section 'install/swap') -or (Test-Section 'install/updater')) {
    # What both parts of the install section use: a scratch folder, install.ps1's text and its release check call.
    $tmp = Join-Path $out 'install'
    if (Test-Path $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    New-Item -ItemType Directory -Force $tmp | Out-Null
    $text = [IO.File]::ReadAllText((Join-Path $root 'install.ps1'))
    $iRu = $text.IndexOf('Register-ReleaseUpdate -Updater')
}

if (Test-Section 'install/swap') {
    Write-Host ''
    Write-Host 'Installer self-test gate and safe swap' -ForegroundColor Cyan
    # The real install.ps1 is never run here: its swap functions run on stub files in a scratch folder.
    . (Join-Path $root 'tools\install-swap.ps1')
    $report = Join-Path $tmp 'selftest.txt'
    Write-Result (Invoke-SelfTest $exe $report) 'the new build passes --selftest' ("(report: " + $(if (Test-Path $report) { (Get-Content $report -Encoding UTF8) -join ' | ' } else { 'none' }) + ")")
    $lastLine = if (Test-Path $report) { @(Get-Content $report -Encoding UTF8 | Where-Object { $_.Trim() -ne '' })[-1] } else { '' }
    Write-Result ($lastLine -match '^\d+ passed, 0 failed$') "self-test report ends '$lastLine'" ''
    # A build that does not know --selftest (any other exe) must fail the gate, and a stale report must not count.
    Set-Content -LiteralPath $report -Value '9 passed, 0 failed' -Encoding UTF8
    $stub = Join-Path $tmp 'NotTheWidget.exe'
    Copy-Item -LiteralPath (Join-Path $env:WINDIR 'System32\whoami.exe') -Destination $stub
    Write-Result (-not (Invoke-SelfTest $stub $report)) 'a build without a passing self-test fails the gate' ''
    Write-Result (-not (Test-Path $report)) 'the stale self-test report was deleted first' ''
    $inst = Join-Path $tmp 'MachinesWidget.exe'; $new = Join-Path $tmp 'MachinesWidget.new.exe'; $old = Join-Path $tmp 'MachinesWidget.old.exe'
    Write-Result (-not (Backup-Exe $inst)) 'a first install has no previous version to keep' ''
    Write-Result (-not (Restore-OldExe $inst)) 'nothing to put back without a kept copy' ''
    Set-Content -LiteralPath $inst -Value 'old' -Encoding ASCII
    Set-Content -LiteralPath $new -Value 'new' -Encoding ASCII
    Write-Result ((Backup-Exe $inst) -and (Get-Content -LiteralPath $old) -eq 'old') 'the installed exe is kept as MachinesWidget.old.exe' ''
    Write-Result ((Install-NewExe $new $inst) -and (Get-Content -LiteralPath $inst) -eq 'new' -and -not (Test-Path $new)) 'the new build replaces the installed exe' ''
    Write-Result ((Restore-OldExe $inst) -and (Get-Content -LiteralPath $inst) -eq 'old' -and -not (Test-Path $old)) 'a failed start puts the previous version back' ''
    [void](Backup-Exe $inst); Remove-OldExe $inst
    Write-Result (-not (Test-Path $old)) 'a passing install removes the kept copy' ''
    # install.ps1 itself: it parses, and runs the self-test gate before it backs up and replaces the installed exe.
    $errs = $null
    [void][System.Management.Automation.Language.Parser]::ParseInput($text, [ref]$null, [ref]$errs)
    Write-Result ($errs.Count -eq 0) 'install.ps1 parses' (($errs | ForEach-Object { $_.Message }) -join ' | ')
    $iGate = $text.IndexOf('Invoke-SelfTest $new'); $iBackup = $text.IndexOf('Backup-Exe $exe'); $iUndo = $text.IndexOf('Undo-Install "')
    Write-Result ($iGate -gt 0 -and $iBackup -gt $iGate -and $iUndo -gt $iBackup) 'install.ps1 runs the gate, then the backup, then the rollback checks' "(gate $iGate, backup $iBackup, rollback $iUndo)"
    # A failed install names where to look: the rollback prints the log's path before it stops.
    $undo = [regex]::Match($text, '(?s)function Undo-Install.*?\n\}').Value
    Write-Result ($undo -match "widget\.log" -and $undo.IndexOf('widget.log') -lt $undo.IndexOf('throw')) 'a rolled-back install points to widget.log' ''
    # A build that writes "0 passed, 0 failed" must also fail the gate: at least 1 check must pass.
    $zeroStub = Join-Path $tmp 'ZeroSelfTest.cmd'
    Set-Content -LiteralPath $zeroStub -Value "@echo off`r`necho 0 passed, 0 failed>`"%~2`"`r`nexit /b 0" -Encoding ASCII
    Write-Result ((-not (Invoke-SelfTest $zeroStub $report)) -and (Test-Path -LiteralPath $report)) 'a 0 passed, 0 failed report fails the gate' ''
    # uninstall.ps1 itself parses and moves out of the widget folder before deleting it.
    $uErrs = $null; $uText = [IO.File]::ReadAllText((Join-Path $root 'uninstall.ps1'))
    [void][System.Management.Automation.Language.Parser]::ParseInput($uText, [ref]$null, [ref]$uErrs)
    Write-Result ($uErrs.Count -eq 0 -and $uText.IndexOf('Set-Location') -gt 0 -and $uText.IndexOf('Set-Location') -lt $uText.IndexOf('Remove-Item -LiteralPath $dir')) 'uninstall.ps1 parses and leaves the widget folder before deleting it' (($uErrs | ForEach-Object { $_.Message }) -join ' | ')
    # Stop-Widget terminates the whole process tree (not only direct children), and a task registration/start error rolls back.
    $stopFn = [regex]::Match($text, '(?s)function Stop-Widget.*?\n\}').Value
    Write-Result ($stopFn -match 'taskkill\.exe.*\/T \/F') 'install.ps1 Stop-Widget terminates the full widget process tree' ''
    Write-Result ($text -match '(?s)Register-ScheduledTask.*?Start-ScheduledTask.*?catch\s*\{\s*Undo-Install') 'install.ps1 rolls back via Undo-Install if scheduled task registration or start fails' ''
    # The hourly release check is turned on last, after the new version runs, and a failure there never stops it.
    $iOld = $text.IndexOf('Remove-OldExe $exe')
    Write-Result ($iOld -gt 0 -and $iRu -gt $iOld -and $text.Substring($iRu) -notmatch 'throw|Undo-Install') 'install.ps1 turns on the release check only after a good install, and never fails on it' "(reported in $iOld, release check $iRu)"
}

if (Test-Section 'install/updater') {
    Write-Host ''
    Write-Host 'Hourly release check (widget-release-update.ps1)' -ForegroundColor Cyan
    . (Join-Path $root 'tools\release-update.ps1')
    # Stub updaters stand in for widget-release-update.ps1: each run adds a line to tries.txt; a "locked" stub fails
    # with an IOException the first $failFor times, the way a file held right after an install does.
    $ruDir = Join-Path $tmp 'release-update'; New-Item -ItemType Directory -Force $ruDir | Out-Null
    function New-StubUpdater([string]$Name, [int]$FailFor, [string]$Message) {
        $path = Join-Path $ruDir "$Name.ps1"; $count = Join-Path $ruDir "$Name.tries.txt"
        Remove-Item -LiteralPath $count -Force -ErrorAction SilentlyContinue
        $body = @"
param([switch]`$Register, [string]`$Widget, [string]`$Repo, [string]`$Asset, [string]`$Installer, [string]`$SourceDir)
Add-Content -LiteralPath '$count' -Value "`$Widget|`$Repo|`$Asset|`$Installer"
if (@(Get-Content -LiteralPath '$count').Count -le $FailFor) { [Console]::Error.WriteLine('$Message'); exit 1 }
exit 0
"@
        Set-Content -LiteralPath $path -Value $body -Encoding ASCII
        return $path
    }
    function Get-StubTries([string]$Name) { $c = Join-Path $ruDir "$Name.tries.txt"; if (Test-Path $c) { @(Get-Content -LiteralPath $c) } else { @() } }
    $savedModulePath = $env:PSModulePath
    $env:PSModulePath = [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    try {
        $r = Register-ReleaseUpdate -Updater (New-StubUpdater 'ok' 0 '') -SourceDir $root -PauseMs 10
        $args0 = @(Get-StubTries 'ok')
        Write-Result ($r.Ok -and $r.Tries -eq 1) 'a working updater registers on the first try' "(ok $($r.Ok), tries $($r.Tries), why '$($r.Why)')"
        Write-Result ($args0.Count -eq 1 -and $args0[0] -eq 'Machines Widget|Solarity-AI/hephaestus-machine-fleet-status-widget|machines-widget.zip|install.ps1') 'it registers this repo, its zip and install.ps1' "(got '$($args0 -join ' / ')')"
        $r = Register-ReleaseUpdate -Updater (New-StubUpdater 'locked1' 1 'System.IO.IOException: The process cannot access the file') -SourceDir $root -PauseMs 10
        Write-Result ($r.Ok -and $r.Tries -eq 2) 'a file locked once (IOException) is retried and then registers' "(ok $($r.Ok), tries $($r.Tries))"
        $r = $null; $threw = $false
        try { $r = Register-ReleaseUpdate -Updater (New-StubUpdater 'locked' 99 'System.IO.IOException: locked for good') -SourceDir $root -PauseMs 10 } catch { $threw = $true }
        Write-Result (-not $threw -and -not $r.Ok -and $r.Tries -eq 3 -and $r.Why -match 'IOException') 'a file that stays locked gives up after 3 tries with the reason, without throwing' "(threw $threw, tries $($r.Tries), why '$($r.Why)')"
        $r = Register-ReleaseUpdate -Updater (New-StubUpdater 'broken' 99 'some other failure') -SourceDir $root -PauseMs 10
        Write-Result (-not $r.Ok -and $r.Tries -eq 1 -and $r.Why -eq 'some other failure') 'any other failure is not retried and is reported' "(tries $($r.Tries), why '$($r.Why)')"
        $r = Register-ReleaseUpdate -Updater (Join-Path $ruDir 'missing.ps1') -SourceDir $root
        Write-Result (-not $r.Ok -and $r.Why -match 'missing') 'a missing updater is a note' "(why '$($r.Why)')"

        # From an app sandbox (#161) install.ps1 re-runs itself outside it: Invoke-OutsideSandbox starts it with -TaskLog,
        # waits for INSTALLER-EXIT:<code> in that transcript, prints the run's own lines and returns the code. Stub
        # installers stand in (-NoTask: a hidden process instead of the temporary scheduled task); the failing one uses
        # install.ps1's own -TaskLog start and trap lines, so an error there still reports its exit code.
        $head = [regex]::Match($text, '(?m)^if \(\$TaskLog\) \{ try \{ Start-Transcript.*$').Value
        $trap = [regex]::Match($text, '(?m)^trap \{.*$').Value
        Write-Result ($head -ne '' -and $trap -match 'INSTALLER-EXIT:1') 'install.ps1 writes its -TaskLog transcript and ends a failed run with INSTALLER-EXIT:1' "(start '$head', trap '$trap')"
        function New-StubInstaller([string]$Name, [string]$Body) {
            $path = Join-Path $ruDir "$Name-install.ps1"
            Set-Content -LiteralPath $path -Value ("param([string]`$TaskLog)`r`n`$ErrorActionPreference = 'Stop'`r`n$head`r`n$trap`r`n$Body") -Encoding ASCII
            return $path
        }
        $okBody = "Write-Host 'OK Installed stub'`r`nWrite-Host 'OK Hourly release check is on'`r`nWrite-Host 'INSTALLER-EXIT:0'; Stop-Transcript | Out-Null"
        $log = Join-Path $ruDir 'install-last.log'
        $shown = & { Invoke-OutsideSandbox -Installer (New-StubInstaller 'ok' $okBody) -Log $log -NoTask -TimeoutSec 60 -PollMs 200 } 6>&1
        $code = @($shown | Where-Object { $_ -is [int] })[-1]
        $lines = @($shown | Where-Object { $_ -isnot [int] } | ForEach-Object { "$_" } | Where-Object { $_.Trim() })
        Write-Result ($code -eq 0 -and $lines -contains 'OK Installed stub' -and $lines -contains 'OK Hourly release check is on') 'a sandboxed install re-runs outside the sandbox, shows its output and returns 0' "(code $code, lines '$($lines -join ' / ')')"
        Write-Result (-not ($lines | Where-Object { $_ -match 'INSTALLER-EXIT|Transcript started|PS>|^\*{10}|Windows PowerShell transcript' })) 'it shows the run''s lines without the transcript header, footer or exit marker' "(lines '$($lines -join ' / ')')"
        $shown = & { Invoke-OutsideSandbox -Installer (New-StubInstaller 'throws' "Write-Host 'building'`r`nthrow 'Build failed'") -Log $log -NoTask -TimeoutSec 60 -PollMs 200 } 6>&1
        $code = @($shown | Where-Object { $_ -is [int] })[-1]
        Write-Result ($code -eq 1) 'a failed re-run (an error in install.ps1) returns exit code 1' "(code $code)"
        # The re-run returns once it reads INSTALLER-EXIT, while its powershell may still be closing the transcript (the
        # log): wait for the stubs to exit before writing the log, or a busy PC fails here with "being used by another process".
        Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.CommandLine -match '(ok|throws)-install\.ps1' } |
            ForEach-Object { Wait-Process -Id $_.ProcessId -Timeout 20 -ErrorAction SilentlyContinue }
        # The log still held open by an earlier run (here: a stale one ending INSTALLER-EXIT:1) is never read as this run's.
        [IO.File]::WriteAllText($log, "**********`r`n**********`r`nold run`r`nINSTALLER-EXIT:1`r`n")
        $held = New-Object IO.FileStream($log, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try { $shown = & { Invoke-OutsideSandbox -Installer (New-StubInstaller 'hangs' 'Start-Sleep -Seconds 30') -Log $log -NoTask -TimeoutSec 2 -PollMs 200 } 6>&1 }
        finally { $held.Dispose() }
        $code = @($shown | Where-Object { $_ -is [int] })[-1]
        Write-Result ($code -eq 1 -and ($shown -join ' ') -match 'did not finish within 2 s') 'a re-run that never finishes gives up with exit code 1 and the log''s path' "(code $code, shown '$($shown -join ' / ')')"
        Start-Sleep -Milliseconds 300
        $leftover = @(Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match 'hangs-install\.ps1' })
        Write-Result ($leftover.Count -eq 0) 'a timed-out sandbox re-run stops its hanging process before returning' "($($leftover.Count) left)"
        foreach ($p in $leftover) { Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue }
        # A run that never starts (here: no installer at that path, so no log) returns -1: install.ps1 then installs in
        # the sandbox as before, so the re-run never turns a working install into a failed one.
        $shown = & { Invoke-OutsideSandbox -Installer (Join-Path $ruDir 'missing-install.ps1') -Log $log -NoTask -StartSec 2 -TimeoutSec 60 -PollMs 200 } 6>&1
        $code = @($shown | Where-Object { $_ -is [int] })[-1]
        Write-Result ($code -eq -1 -and ($shown -join ' ') -match 'did not start within 2 s') 'a re-run that never starts returns -1 (install in the sandbox instead)' "(code $code, shown '$($shown -join ' / ')')"
    } finally { $env:PSModulePath = $savedModulePath }
    # install.ps1 re-runs itself before it builds anything, only outside a -TaskLog run (no loop), and always turns
    # the release check on in the run that does the install (no sandbox skip left).
    $iSand = $text.IndexOf('if (-not $TaskLog -and (Test-AppDataRedirected))'); $iOut = $text.IndexOf('Invoke-OutsideSandbox -Installer $PSCommandPath')
    $iBuild = $text.IndexOf('& $csc'); $iEnd = $text.LastIndexOf("Write-Host 'INSTALLER-EXIT:0'")
    Write-Result ($iSand -gt 0 -and $iOut -gt $iSand -and $iBuild -gt $iOut -and $iEnd -gt $iRu -and ([regex]::Matches($text, 'Test-AppDataRedirected')).Count -eq 1 -and $text -match 'if \(\$outside -ge 0\) \{ exit \$outside \}' -and $text -match '(?s)if \(\$sandboxed\) \{.*Register-ReleaseUpdate -Updater') 'install.ps1 re-runs itself outside a sandbox before the build, registers the release check there, and installs in the sandbox when that run never starts' "(check $iSand, re-run $iOut, build $iBuild, release check $iRu, exit marker $iEnd)"
    # The uninstaller turns the release check off (its task and folder) before it removes the widget's folder.
    $un = [IO.File]::ReadAllText((Join-Path $root 'uninstall.ps1'))
    $iUnreg = $un.IndexOf('-Unregister -Widget'); $iTask = $un.IndexOf("'Machines Widget release update'"); $iRm = $un.IndexOf('Remove-Item -LiteralPath $dir')
    Write-Result ($iUnreg -gt 0 -and $iTask -gt 0 -and $iRm -gt $iUnreg -and $iRm -gt $iTask) 'uninstall.ps1 removes the release check before the widget folder' "(unregister $iUnreg, task $iTask, remove $iRm)"
    $errs = $null; [void][System.Management.Automation.Language.Parser]::ParseInput($un, [ref]$null, [ref]$errs)
    Write-Result ($errs.Count -eq 0) 'uninstall.ps1 parses' (($errs | ForEach-Object { $_.Message }) -join ' | ')
    # The updater itself, with the shared test every Solarity widget runs on its copy (tests/widget-release-update-test.ps1):
    # a fake GitHub release on disk, the hourly task it builds, install, refuse, never downgrade, unregister. No network
    # and no Task Scheduler change. Its own process (it ends with exit); each FAIL line it prints counts as 1 failure here.
    $wruLog = Join-Path $out 'widget-release-update-test.txt'
    $savedModulePath = $env:PSModulePath
    $env:PSModulePath = [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    try {
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
            "`"$(Join-Path $PSScriptRoot 'widget-release-update-test.ps1')`"", '-Script', "`"$(Join-Path $root 'widget-release-update.ps1')`"") `
            -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $wruLog -RedirectStandardError "$wruLog.err"
    } finally { $env:PSModulePath = $savedModulePath }
    $wru = @(Get-Content -LiteralPath $wruLog -ErrorAction SilentlyContinue)
    $wruPass = @($wru | Where-Object { $_ -match '^PASS ' }).Count
    foreach ($f in @($wru | Where-Object { $_ -match '^FAIL ' })) { Write-Result $false "widget-release-update-test.ps1: $($f.Substring(5))" "(log $wruLog)" }
    Write-Result ($p.ExitCode -eq 0 -and $wruPass -ge 28 -and $wru -contains 'All widget-release-update checks passed') "the shared release updater test passes ($wruPass checks)" "(exit $($p.ExitCode), log $wruLog)"
}

if (Test-Section 'package') {
    Write-Host ''
    Write-Host 'Release zip' -ForegroundColor Cyan
    # A version bump merge and a v<x.y.z> tag push start 2 Release runs: they share 1 concurrency group (no ref in it)
    # and the publish step accepts a release the other run already made, so the slower run skips instead of failing (same race as Solarity-AI/system-stats-widget#546).
    $relYml = [IO.File]::ReadAllText((Join-Path $root '.github\workflows\release.yml'))
    $relGroup = [regex]::Match($relYml, '(?m)^concurrency:\s*\r?\n\s+group:\s*(.+?)\s*$').Groups[1].Value
    Write-Result (($relGroup.Length -gt 0) -and ($relGroup -notmatch 'github\.(ref|ref_name|sha|run_id)')) 'release.yml has 1 concurrency group for main and tags' "(group '$relGroup')"
    Write-Result ($relYml -match '(?s)gh release create .*?gh release view \$tag') 'release.yml publish step accepts a release another run already made' ''
    Write-Result ($relYml -match '\$title = "\$tag \$\(\[char\]0xB7\) \$day"[\s\S]*--title \$title ') 'release.yml titles the release with the tag and the Dallas date' ''
    # This repo is public: a pull request runs an outside contributor's code, so a workflow that pull requests trigger
    # runs on a GitHub-hosted image, never on a self-hosted runner (an owner machine), and its checkout leaves no job
    # token in .git/config. The release (pushes to main and tags) runs on a GitHub-hosted image too.
    foreach ($wf in @(Get-ChildItem -LiteralPath (Join-Path $root '.github\workflows') -Filter '*.yml')) {
        $wfYml = [IO.File]::ReadAllText($wf.FullName)
        $wfOn = [regex]::Match($wfYml, '(?ms)^on:(.*?)(?=^\S|\z)').Groups[1].Value
        # runs-on on 1 line, as a [list] or as a block list (runs-on: then - self-hosted lines)
        $selfHosted = @([regex]::Matches($wfYml, '(?m)^([ \t]*)runs-on:(.*(?:\r?\n\1[ \t]+-.*)*)') | Where-Object { $_.Groups[2].Value -match 'self-hosted' } | ForEach-Object { ($_.Value -replace '\s+', ' ').Trim() })
        Write-Result ($selfHosted.Count -eq 0) "$($wf.Name) runs on a GitHub-hosted image, never a self-hosted runner" "(found: $($selfHosted -join ' | '))"
        if ($wfOn -notmatch 'pull_request') { continue }
        $checkouts = [regex]::Matches($wfYml, '(?m)^\s*-?\s*uses:\s*actions/checkout@').Count
        $noPersist = [regex]::Matches($wfYml, '(?m)^\s*persist-credentials:\s*false\s*$').Count
        Write-Result ($checkouts -ge 1 -and $noPersist -ge $checkouts) "$($wf.Name) (pull requests) checks out without keeping the job token" "($checkouts checkouts, $noPersist with persist-credentials: false)"
    }
    $ciYml = [IO.File]::ReadAllText((Join-Path $root '.github\workflows\ci.yml'))
    Write-Result ($ciYml -match 'tools/privacy-check\.sh' -and $ciYml -match 'MW_PRIVATE_WORDS:\s*\$\{\{\s*secrets\.MW_PRIVATE_WORDS\s*\}\}') 'ci.yml runs tools/privacy-check.sh with the MW_PRIVATE_WORDS secret' ''
    $shExe = @((Get-Command sh -ErrorAction SilentlyContinue | ForEach-Object { $_.Source }), (Join-Path $env:ProgramFiles 'Git\bin\sh.exe'), (Join-Path $env:ProgramFiles 'Git\usr\bin\sh.exe')) |
        Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if ($shExe) {
        $prevWords = $env:MW_PRIVATE_WORDS
        try {
            $env:MW_PRIVATE_WORDS = $null
            $pClean = (& $shExe (Join-Path $root 'tools\privacy-check.sh') 2>&1 | Out-String); $rcClean = $LASTEXITCODE
            Write-Result ($rcClean -eq 0 -and $pClean -match 'privacy-check: clean') 'tools/privacy-check.sh passes cleanly without MW_PRIVATE_WORDS' "(exit $rcClean)"
            $env:MW_PRIVATE_WORDS = 'Atlas'
            $pHit = (& $shExe (Join-Path $root 'tools\privacy-check.sh') 2>&1 | Out-String); $rcHit = $LASTEXITCODE
            Write-Result ($rcHit -ne 0 -and $pHit -match 'private names found' -and $pHit -notmatch 'Atlas') 'tools/privacy-check.sh catches a private word without echoing it' "(exit $rcHit)"
            $env:MW_PRIVATE_WORDS = ('zzzz_non' + 'existent_token_xyz' + "`n|")
            $pNorm = (& $shExe (Join-Path $root 'tools\privacy-check.sh') 2>&1 | Out-String); $rcNorm = $LASTEXITCODE
            Write-Result ($rcNorm -eq 0 -and $pNorm -match 'privacy-check: clean') 'tools/privacy-check.sh ignores trailing newlines and empty | branches in MW_PRIVATE_WORDS' "(exit $rcNorm)"
        } finally { $env:MW_PRIVATE_WORDS = $prevWords }
    } else { Write-Result $false 'sh.exe available to test tools/privacy-check.sh' '' }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $dist = Join-Path $out 'dist'
    $log = Join-Path $out 'package.txt'
    # Run from PowerShell 7 (Claude Code's PowerShell tool), the child Windows PowerShell inherits PowerShell 7's
    # module path and loses Get-FileHash and other cmdlets: give it Windows PowerShell's own module path.
    $savedModulePath = $env:PSModulePath
    $env:PSModulePath = [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    try {
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(Join-Path $root 'tools\package.ps1')`"", '-Dist', "`"$dist`"") -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $log
    } finally { $env:PSModulePath = $savedModulePath }
    Write-Result ($p.ExitCode -eq 0) 'tools\package.ps1 exits 0' ("(exit $($p.ExitCode); " + ((Get-Content $log -ErrorAction SilentlyContinue) -join ' | ') + ")")
    $zipPath = Join-Path $dist 'machines-widget.zip'
    if (Test-Path $zipPath) {
        $z = [IO.Compression.ZipFile]::OpenRead($zipPath)
        try { $names = @($z.Entries | ForEach-Object { $_.FullName }) } finally { $z.Dispose() }
        foreach ($n in 'src/MachinesWidget.cs', 'src/WidgetStrip.cs', 'install.ps1', 'uninstall.ps1', 'tools/install-swap.ps1', 'tools/release-update.ps1', 'widget-release-update.ps1', 'Install Machines Widget.cmd', 'README.md', 'CHANGELOG.md', 'LICENSE') {
            Write-Result ($names -contains $n) "zip holds $n" ''
        }
        Write-Result (-not ($names | Where-Object { $_ -match '\.(exe|pdb)$' -or $_ -like 'tests/*' })) 'zip holds no exe, pdb or tests' ''
        $sumsPath = Join-Path $dist 'SHA256SUMS.txt'
        $sum = $(if (Test-Path -LiteralPath $sumsPath) { Get-Content -LiteralPath $sumsPath -Encoding UTF8 | Select-Object -First 1 } else { '(no SHA256SUMS.txt)' })
        $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Result ($sum -eq "$hash  machines-widget.zip") 'SHA256SUMS.txt matches the zip' "(got '$sum')"
        $notesPath = Join-Path $dist 'release-notes.md'
        $notes = $(if (Test-Path -LiteralPath $notesPath) { [IO.File]::ReadAllText($notesPath) } else { '' })
        Write-Result ($notes -match 'Get-FileHash' -and $notes -notmatch '(?m)^## ') 'release-notes.md holds 1 version and the checksum step' ''
        $pkgFn = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'tools\package.ps1')), '(?ms)^function ConvertTo-ZipReadme.*?^\}').Value
        . ([scriptblock]::Create($pkgFn))
        $zipHtml = ConvertTo-ZipReadme '<a href="docs/what-is-proven.md"><img src="docs/a.png"></a>' '1.11.0'
        Write-Result ($zipHtml -eq '<a href="https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/v1.11.0/docs/what-is-proven.md"><img src="https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/v1.11.0/docs/a.png?raw=true"></a>') 'ConvertTo-ZipReadme adds ?raw=true to HTML src/images only, never doc href links' "(got '$zipHtml')"
        $zipFrag = ConvertTo-ZipReadme '[Guide](./docs/PRODUCT.md#top) ![](docs/shot.png#gh-dark-mode-only) <img src="./docs/b.png#gh-light-mode-only">' '1.11.0'
        $wantFrag = '[Guide](https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/v1.11.0/docs/PRODUCT.md#top) ![](https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/v1.11.0/docs/shot.png?raw=true#gh-dark-mode-only) <img src="https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/v1.11.0/docs/b.png?raw=true#gh-light-mode-only">'
        Write-Result ($zipFrag -eq $wantFrag) 'ConvertTo-ZipReadme strips ./ and puts ?raw=true before #fragments on images' "(got '$zipFrag')"
        # The real updater, on the unzipped release as the hourly run sees it: -Register (as install.ps1 runs it)
        # records the widget's version, which must be Program.Version (the release tag), and -Unregister removes it.
        # No Task Scheduler change and no network: SOLARITY_WIDGET_UPDATE_NO_TASK and a scratch home.
        $unz = Join-Path $out 'dist-unzipped'
        if (Test-Path $unz) { Remove-Item -LiteralPath $unz -Recurse -Force }
        [IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $unz)
        $ruHome = Join-Path $out 'widget-updates'
        if (Test-Path $ruHome) { Remove-Item -LiteralPath $ruHome -Recurse -Force }
        $progVer = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'src\MachinesWidget.cs')), 'public const string Version = "([0-9.]+)";').Groups[1].Value
        $saved = @($env:SOLARITY_WIDGET_UPDATE_HOME, $env:SOLARITY_WIDGET_UPDATE_NO_TASK, $env:PSModulePath)
        $env:SOLARITY_WIDGET_UPDATE_HOME = $ruHome; $env:SOLARITY_WIDGET_UPDATE_NO_TASK = '1'
        $env:PSModulePath = [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
        try {
            . (Join-Path $unz 'tools\release-update.ps1')
            $r = Register-ReleaseUpdate -Updater (Join-Path $unz 'widget-release-update.ps1') -SourceDir $unz
            $cfgPath = Join-Path $ruHome 'machines-widget\config.json'
            $cfg = $(if (Test-Path $cfgPath) { Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8 | ConvertFrom-Json } else { $null })
            Write-Result ($r.Ok -and $cfg -and $cfg.repo -eq 'Solarity-AI/hephaestus-machine-fleet-status-widget' -and $cfg.asset -eq 'machines-widget.zip' -and $cfg.installer -eq 'install.ps1' -and (Test-Path (Join-Path $unz $cfg.installer))) 'the zipped updater registers this repo, its zip and an installer the zip holds' "(ok $($r.Ok), why '$($r.Why)', config $($cfg | ConvertTo-Json -Compress))"
            Write-Result ($cfg -and $cfg.version -eq $progVer) "the version the updater reads from the release is Program.Version ($progVer)" "(got '$($cfg.version)')"
            Write-Result (Test-Path (Join-Path $ruHome 'machines-widget\widget-release-update.ps1')) 'the updater keeps its own copy for the hourly task' ''
            $null = & (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $unz 'widget-release-update.ps1') -Unregister -Widget 'Machines Widget' 2>&1
            Write-Result ($LASTEXITCODE -eq 0 -and -not (Test-Path (Join-Path $ruHome 'machines-widget'))) 'the updater -Unregister (run by uninstall.ps1) removes it' "(exit $LASTEXITCODE)"
        } finally { $env:SOLARITY_WIDGET_UPDATE_HOME, $env:SOLARITY_WIDGET_UPDATE_NO_TASK, $env:PSModulePath = $saved }
    } else { Write-Result $false 'machines-widget.zip written' '' }
}

if (Test-Section 'ux') {
    # Every clock time on screen goes through UsageInfo.Clock (UsageInfo.ClockZone), which the test modes fix to US
    # Central: a ToLocalTime() formatted for display would make the expected output depend on the machine's zone.
    $srcText = [IO.File]::ReadAllText((Join-Path $root 'src\MachinesWidget.cs'))
    $localShown = @([regex]::Matches($srcText, 'ToLocalTime\(\)\s*\.\s*(DateTime|ToString|Hour)|\.LocalDateTime\b|DateTimeKind\.Local\b'))
    Write-Result ($localShown.Count -eq 0) 'clock times on screen use UsageInfo.Clock, never ToLocalTime() or OS-local kind' "($($localShown.Count) found)"
}

if (Test-Section 'agents') {
    Write-Host ''
    Write-Host 'Agent instructions and guard rules' -ForegroundColor Cyan
    # AGENTS.md is what every AI agent session loads first: each class it maps, section it lists and repo path it names
    # must exist, and .claude/settings.json must parse and keep the rules that stop live modes and shared-file edits.
    $agents = [IO.File]::ReadAllText((Join-Path $root 'AGENTS.md'))
    # ReadAllText hides broken bytes; GitHub Pages stops at the first text file that is not valid UTF-8.
    $utf8 = $true
    try { [void](New-Object Text.UTF8Encoding($false, $true)).GetString([IO.File]::ReadAllBytes((Join-Path $root 'AGENTS.md'))) } catch { $utf8 = $false }
    Write-Result $utf8 'AGENTS.md is valid UTF-8' ''
    $src = [IO.File]::ReadAllText((Join-Path $root 'src\MachinesWidget.cs'))
    $map = [regex]::Match($agents, '(?s)## Build and layout(.*?)\n## ').Groups[1].Value
    $classes = @([regex]::Matches($map, '`([A-Z][A-Za-z]+)`') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    $missing = @($classes | Where-Object { $src -notmatch "\b(class|struct|enum) $_\b|\bstatic [\w<>\[\]]+ $_\(" })
    Write-Result ($classes.Count -ge 15 -and $missing.Count -eq 0) "AGENTS.md maps $($classes.Count) classes and methods that exist in src/MachinesWidget.cs" "(missing: $($missing -join ', '))"
    $listed = @($sections | Where-Object { $agents -match ('`' + $_ + '`') })
    Write-Result ($listed.Count -eq $sections.Count) "AGENTS.md lists all $($sections.Count) -Only sections" "(listed: $($listed -join ', '))"
    $paths = @([regex]::Matches($agents, '`((?:src|tools|tests|\.github|\.claude|docs)/[A-Za-z0-9_./-]+\.[a-z0-9]+)`') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
    $gone = @($paths | Where-Object { -not (Test-Path -LiteralPath (Join-Path $root $_)) })
    Write-Result ($paths.Count -ge 8 -and $gone.Count -eq 0) "the $($paths.Count) repo paths AGENTS.md names exist" "(missing: $($gone -join ', '))"
    $settings = $null
    try { $settings = [IO.File]::ReadAllText((Join-Path $root '.claude\settings.json')) | ConvertFrom-Json } catch { }
    Write-Result ($null -ne $settings) '.claude/settings.json parses' ''
    $deny = @(); $allow = @()
    if ($settings) { $deny = @($settings.permissions.deny); $allow = @($settings.permissions.allow) }
    $needDeny = @('Edit(./src/WidgetStrip.cs)', 'Write(./src/WidgetStrip.cs)', 'Bash(ssh:*)')
    foreach ($tool in 'Bash', 'PowerShell') { foreach ($m in '*--render *', '*--render-focus*', '*--render-details*') { $needDeny += "$tool($m)" } }
    $lost = @($needDeny | Where-Object { $deny -notcontains $_ })
    Write-Result ($lost.Count -eq 0) 'settings deny the live render modes, ssh and in-place WidgetStrip.cs edits' "(missing: $($lost -join ', '))"
    # Every deny rule above must leave the offline test mode alone (a pattern is a prefix with * wildcards).
    $sampleCmd = 'tests/out/MachinesWidget-test.exe --render-sample tests/out/render'
    $hits = @($deny | Where-Object { $_ -match '^(Bash|PowerShell)\((.*)\)$' } | Where-Object {
        $pat = [regex]::Match($_, '^(?:Bash|PowerShell)\((.*)\)$').Groups[1].Value -replace ':\*$', '*'
        $sampleCmd -like $pat })
    Write-Result ($hits.Count -eq 0) 'no deny rule matches the offline --render-sample mode' "(matched by: $($hits -join ', '))"
    $needAllow = @('Bash(powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1:*)', 'PowerShell(./tests/run-tests.ps1:*)', 'Bash(sh tools/privacy-check.sh)')
    $lostAllow = @($needAllow | Where-Object { $allow -notcontains $_ })
    Write-Result ($lostAllow.Count -eq 0) 'settings allow the verify command from Bash and PowerShell and the privacy check' "(missing: $($lostAllow -join ', '))"
}

Write-Host ''
if ($fail -eq 0) {
    # 'All tests passed' is the proof a pull request pastes, so only the full run prints it.
    if ($Only.Count -gt 0) { Write-Host "Section(s) $($Only -join ', ') passed (not the full run)" -ForegroundColor Green; exit 0 }
    Write-Host 'All tests passed' -ForegroundColor Green; exit 0
}
Write-Host "$fail test(s) failed" -ForegroundColor Red
exit 1

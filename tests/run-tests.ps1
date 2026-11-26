# Local test: builds the widget into tests\out (ignored by git) with Windows' own C# compiler, runs its 6 test modes
# (--test-plan, --test-levels, --test-probe, --test-ux, --test-strip, --render-sample) on the synthetic fixtures, and
# compares with the expected results. None of them touches the network.
# Run:  powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1
# One section while you work (the full run is still the check before a pull request):
#       powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1 -Only levels
#       (plan, levels, probe, ux, strip, render; several as -Only plan,ux)
param([string[]]$Only = @())
$ErrorActionPreference = 'Stop'
$sections = 'plan', 'levels', 'probe', 'ux', 'strip', 'render'
# powershell -File passes "-Only plan,ux" as 1 string: split it here.
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' })
foreach ($s in $Only) {
    if ($sections -notcontains $s) { Write-Host "X unknown section '$s': use $($sections -join ', ')" -ForegroundColor Red; exit 1 }
}
function Test-Section([string]$name) { return $Only.Count -eq 0 -or $Only -contains $name }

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
    Write-Host 'Windows probe size' -ForegroundColor Cyan
    $res = Join-Path $out 'probe.txt'
    $p = Start-Process -FilePath $exe -ArgumentList @('--test-probe', "`"$res`"") -Wait -PassThru -WindowStyle Hidden
    $lens = if (Test-Path $res) { @(Get-Content $res -Encoding UTF8 | Where-Object { $_ -match '^\S+ \d+$' }) } else { @() }
    Write-Result ($p.ExitCode -eq 0 -and $lens.Count -eq 3) 'probe lengths written' "(got $($lens.Count) lines)"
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
    Write-Result ($p.ExitCode -eq 0 -and $got -eq $want) 'focused card rows, footer, menu and pill cells match ux.expected' ("`n    diff: " + ((Compare-Object ($want -split "`n") ($got -split "`n") | ForEach-Object { $_.SideIndicator + ' ' + $_.InputObject }) -join ' | '))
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
    # Each view: scale, the taskbar height in pixels (48 DIP) and the card's height limit (the work area less 2 gaps).
    foreach ($v in @(@{ n = 'laptop'; s = 1.25; bar = 60; max = 1128 }, @{ n = 'monitor'; s = 1.0; bar = 48; max = 1380 })) {
        foreach ($t in 'dark', 'light') {
            foreach ($k in 'pill', 'pill-hover', 'card', 'details') {
                $f = Join-Path $dir "$k-$($v.n)-$t.png"
                if (-not (Test-Path $f)) { Write-Result $false "$k-$($v.n)-$t.png written" ''; continue }
                $img = [System.Drawing.Image]::FromFile($f); $w = $img.Width; $h = $img.Height; $img.Dispose()
                if ($k -eq 'card') { Write-Result ($h -le $v.max) "$k-$($v.n)-$t ${w}x$h fits $($v.max) px" '' }
                elseif ($k -eq 'details') { Write-Result ($w -le [int](900 * $v.s) -and $h -gt 300) "$k-$($v.n)-$t ${w}x$h fits the 900 DIP wide view (scrolls when taller)" '' }
                else { Write-Result ($h -le $v.bar -and $w -le [int](200 * $v.s)) "$k-$($v.n)-$t ${w}x$h fits the taskbar" '' }
            }
        }
    }
    foreach ($n in 'first-run-pill-laptop-dark', 'first-run-card-laptop-dark', 'squeezed-card-laptop-dark', 'menu-laptop-dark', 'menu-monitor-light') {
        Write-Result (Test-Path (Join-Path $dir "$n.png")) "$n.png written" ''
    }
}

Write-Host ''
if ($fail -eq 0) {
    # 'All tests passed' is the proof a pull request pastes, so only the full run prints it.
    if ($Only.Count -gt 0) { Write-Host "Section(s) $($Only -join ', ') passed (not the full run)" -ForegroundColor Green; exit 0 }
    Write-Host 'All tests passed' -ForegroundColor Green; exit 0
}
Write-Host "$fail test(s) failed" -ForegroundColor Red
exit 1

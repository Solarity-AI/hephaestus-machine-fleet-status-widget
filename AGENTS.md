# Rules for AI agents

Verify: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1` (Windows only; works the same from Bash and
PowerShell; about 25 s; prints `All tests passed` and exits 0).
CI (`.github/workflows/ci.yml`, a Windows runner on the owner's PC, offline while it sleeps) runs it on every pull
request; still run it locally first and paste its last line in the PR.
One section while you work: add `-Only <section>` (`plan`, `levels`, `probe`, `ux`, `strip`, `render`, `install`,
`package`; several as
`-Only plan,ux`). It ends `Section(s) … passed (not the full run)`, which is not PR proof.

A Windows taskbar pill that shows the state of the owner's 5 computers (working, idle, offline) by running ssh checks.
What it shows and why is in [README.md](README.md).

## Build and layout

- `src/MachinesWidget.cs`: the whole app, 1 C# file, built with Windows' own `csc.exe`
  (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), no .NET SDK, so C# 5 only. Its header comment lists
  every command-line mode. Where things live, by class name:
  - `Rules`: the 3 states and the problem rules (working within 5 min, stale heartbeat, full disk, low battery).
  - `Probes`: the read-only ssh probe scripts sent to each machine; `Collector`: one collection round, parsing the
    probe output and the Olympus heartbeats.
  - `SessionParser`, `Plan`, `Prompts`: reading a Claude Code transcript (task step, last prompt); `WorkInfo`,
    `UsageInfo`: the extended view's work-hours runs and Claude usage.
  - `MachineConfig`: the machine list from `config.json` (live-reloaded; the built-in 5 when there is none);
    `UptimeHistory`: `history.json` and the 15-day uptime bars.
  - `Painter`: drawing the pill, card, menu and extended view; `Widget`: the window, hover, menu and timers;
    `DetailsForm`: the extended view window; `AllMachinesForm` and `MachineFilter`: the Show all machines list;
    `Program`: `Main`, the test modes and `Sample()` data.
- `src/WidgetStrip.cs`: shared with `Solarity-AI/ai-weekly-usage-widgets` (`shared/WidgetStrip.cs`); keep every copy
  identical, so change it there first.
- `tests/run-tests.ps1`: builds a test copy into `tests/out` and runs the test modes (`--test-plan`, `--test-levels`,
  `--test-probe`, `--test-ux`, `--test-strip`, `--render-sample`) against `tests/fixtures`
  (`*.jsonl` input, `*.expected` output, `levels.txt` colour cases); then the installer's self-test gate and swap
  (`tools/install-swap.ps1`, on stub files in `tests/out/install`) and the release zip (`tools/package.ps1 -Dist`).
- `--selftest <report>`: the offline checks `install.ps1` runs on a new build before it replaces the installed one.
- `tools/package.ps1`: builds `dist/machines-widget.zip`, `SHA256SUMS.txt` and `release-notes.md` (dist/ is ignored).
- `install.ps1`, `uninstall.ps1`, `Install Machines Widget.cmd`: install on the owner's PC. Agents never run them. The
  widget's right-click menu turns the scheduled task on and off (Start with Windows) and runs the `uninstall.ps1` that
  `install.ps1` copies next to the exe; its Refresh every, alert, snooze, compact and every-taskbar choices are saved
  in `settings.txt` (with the all-machines list's search, filters and sort), the alert state in `alerts.json`; the
  machine list in `config.json` and the uptime rows in `history.json`. Test modes never read any of these files.

## CI

- This private repo has no CI: GitHub-hosted runners don't start for it, and the org's self-hosted runners are Linux, which can't build this Windows widget.
- So `tests/run-tests.ps1` is the gate: run it locally and see "All tests passed" before every pull request.
- Release by hand: run the tests, then `tools/package.ps1 -Version <x.y.z>`, then `gh release create v<x.y.z> --latest` with the zip, `SHA256SUMS.txt` and the notes `package.ps1` writes.

## See a change

- The verify run leaves PNGs of the pill, card, menu and extended view (dark and light, laptop and monitor scale)
  from fixed sample data in `tests/out/render/`; open them to check a UI change.
- After a deliberate change to what a test mode prints, the run writes what it got to `tests/out/<name>.txt`
  (`plan-*.txt`, `ux.txt`, `strip.txt`): copy it over `tests/fixtures/<name>.expected`, read the diff, run the
  verify again. For a colour rule, add or change a line in `tests/fixtures/levels.txt`.

## Changelog

- Every user-visible change adds 1 plain-words line under `## Unreleased` in `CHANGELOG.md`; a release renames that heading to
  `## <version> (<date>)` and `Program.Version` in `src/MachinesWidget.cs` follows it.
- `sh tools/privacy-check.sh` fails on tokens and Windows user folders in tracked files; run it before a pull request.

## Rules

- Line endings follow `.gitattributes`: CRLF for `.cs`, `.ps1`, `.cmd`; LF for `.jsonl` and `.expected`.
- Never commit `tests\out\`, `dist\`, `*.exe` or `*.pdb` (all in `.gitignore`).
- Fixtures are synthetic: no real host names, IPs, user names or credentials.
- Agents never ssh to the real machines and never run the installed widget against them; use the test modes.
  `--render`, `--render-focus` and `--render-details` are live modes, not test modes: they ssh to every machine and
  call Olympus with the owner's token. Agents never run them; `--render-sample` is the offline one.
- No keyboard shortcuts anywhere.

## Shipping

- 1 issue per piece of work, then a branch `feat/<issue>-<slug>` or `fix/<issue>-<slug>`.
- Commit subjects `feat: … (#<issue>)` or `fix: … (#<issue>)`; the pull request says `Fixes #<issue>` and pastes the
  verify command's last line under How verified.
- Squash merge.

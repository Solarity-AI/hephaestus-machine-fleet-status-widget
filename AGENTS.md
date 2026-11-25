# Rules for AI agents

Verify: `powershell -ExecutionPolicy Bypass -File tests\run-tests.ps1` (Windows only; prints `All tests passed` and exits 0).
There is no CI: run it locally before every pull request and paste its last line in the PR.

A Windows taskbar pill that shows the state of the owner's 5 computers (working, idle, offline) by running ssh checks.
What it shows and why is in [README.md](README.md).

## Build and layout

- `src/MachinesWidget.cs`: the whole app, 1 C# file, built with Windows' own `csc.exe`
  (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), no .NET SDK. Its header comment lists the test modes.
- `src/WidgetStrip.cs`: shared with `Solarity-AI/ai-usage-taskbar-widgets` (`shared/WidgetStrip.cs`); keep every copy
  identical, so change it there first.
- `tests/run-tests.ps1`: builds a test copy into `tests\out` and runs the test modes (`--test-plan`, `--test-levels`,
  `--test-probe`, `--test-ux`, `--test-strip`, `--render-sample`) against `tests\fixtures`
  (`*.jsonl` input, `*.expected` output, `levels.txt` colour cases).
- `install.ps1`, `uninstall.ps1`, `Install Machines Widget.cmd`: install on the owner's PC. Agents never run them.

## Rules

- Line endings follow `.gitattributes`: CRLF for `.cs`, `.ps1`, `.cmd`; LF for `.jsonl` and `.expected`.
- Never commit `tests\out\`, `*.exe` or `*.pdb` (all in `.gitignore`).
- Fixtures are synthetic: no real host names, IPs, user names or credentials.
- Agents never ssh to the real machines and never run the installed widget against them; use the test modes.
- No keyboard shortcuts anywhere.

## Shipping

- 1 issue per piece of work, then a branch `feat/<issue>-<slug>` or `fix/<issue>-<slug>`.
- Commit subjects `feat: … (#<issue>)` or `fix: … (#<issue>)`; the pull request says `Fixes #<issue>` and pastes the
  verify command's last line under How verified.
- Squash merge.

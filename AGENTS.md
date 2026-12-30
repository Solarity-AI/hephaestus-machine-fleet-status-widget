# Rules for AI agents

Verify (Windows only): `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1` from Bash, or
`./tests/run-tests.ps1` from Claude Code's PowerShell tool (it refuses a nested `powershell` call). About 1–1.5 min
(73 s measured); prints `All tests passed` and exits 0. Run it as written, without a pipe: a passing run prints about
6 KB, and a failure line names the check and what it got.
One section while you work (about 10 s): add `-Only <section>` (`plan`, `levels`, `probe`, `ux`, `strip`, `render`,
`install`, `package`, `agents`; several as `-Only plan,ux`). It ends `Section(s) … passed (not the full run)`, which
is not PR proof.

A Windows taskbar pill that shows the state of the computers listed in the user's `config.json` (working, idle,
offline) by running ssh checks. The repo is public: no real machine name, seat, ssh alias, runner, address or person
may be in it; samples, tests and screenshots use the made-up fleet in `SampleConfigJson`.
What it shows and why is in [README.md](README.md).

## Build and layout

- `src/MachinesWidget.cs`: the whole app, 1 C# file of about 9,700 lines, built with Windows' own `csc.exe`
  (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), no .NET SDK, so C# 5 only. Its header comment lists
  every command-line mode. Jump to a class with `git grep -n "class <Name>" src/MachinesWidget.cs` and read that
  range, not the whole file. Where things live, by class name:
  - `Rules`: the 3 states and the problem rules (working = a job, a check or a plan draft of the last 15 min, with `WhyIdle` for the rest, stale heartbeat, full disk, low battery).
  - `Probes`: the read-only ssh probe scripts sent to each machine; `Collector`: one collection round, parsing the
    probe output and the Olympus heartbeats; `Proc`: child processes with timeouts, never with a console window.
  - `Hardware`: the values the widget's own check read (null = not read, shown as "no reading"; `Rules.PickHardware` puts a
    fresh heartbeat before them); `Bridge`: a tablet's values from the running debug bridge of the computer in `via`. It
    talks to the bridge's port and never runs adb; `--test-probe` talks to a made-up bridge.
  - `PlanFeed`, `FeedMachine`, `FeedJob`, `FeedAccount`: each machine's AI accounts, jobs and results from the plan feed,
    the JSON file README.md "Plan feed" defines (`SampleFeedJson` is the made-up one); the widget never decides a result.
  - `SessionParser`, `Plan`, `Prompts`: reading a Claude Code transcript (task step, last prompt); `WorkInfo`,
    `UsageInfo`: the extended view's work-hours runs and Claude usage; `Scores`, `DayScore`: today's 0–100 score per
    machine from the company dashboard (`--save-score-token`, the DPAPI read token, the pill's value row and the 6 parts).
  - `MachineConfig`: the machine list, runner sources, scores address, plan feed file and machines register from `config.json` (live-reloaded; this PC
    alone when there is none; nothing built in); `DeviceRegister` and `DeviceGroup`: reads the 1 machines register (`machines.json`, cached in `machines-register.json`) to group devices as PC, tablet and phone; `UptimeHistory`: `history.json` and the 15-day uptime bars.
  - `Painter`, `Palette`: drawing the pill, card and menu, and every colour; `DayView`: the extended view's cards (their
    places, their drawing and the words the tests read); `DetailsForm`: its window; `Widget`: the pill's window, hover,
    menu and timers; `AllMachinesForm` and `MachineFilter`: the Show all machines list.
  - `Settings`: `settings.txt`; `OfflineAlerts` and `Toast`: the offline notifications and their snooze;
    `StartupTask`: the Start with Windows scheduled task; `HangGuard`: restarts a hung widget; `Log`: `widget.log`.
  - `Program`: `Main`, `Program.Version`, the test modes, `SampleConfig()` (the made-up fleet every test mode uses)
    and `Sample()` data.
- `src/WidgetStrip.cs`: shared with `Solarity-AI/pantheon-ai-weekly-usage-widgets` (`shared/WidgetStrip.cs`); keep every copy
  identical, so change it there first, then copy it here whole (`.claude/settings.json` denies editing it in place).
- `tests/run-tests.ps1`: builds a test copy into `tests/out` and runs the test modes (`--test-plan`, `--test-levels`,
  `--test-probe`, `--test-ux`, `--test-strip`, `--render-sample`) against `tests/fixtures`
  (`*.jsonl` input, `*.expected` output, `levels.txt` colour cases); then the installer's self-test gate and swap
  (`tools/install-swap.ps1`, on stub files in `tests/out/install`), the release zip (`tools/package.ps1 -Dist`) and
  the `agents` section, which checks that this file's class map, section list and paths match the code and that
  `.claude/settings.json` keeps its guard rules.
- `--selftest <report>`: the offline checks `install.ps1` runs on a new build before it replaces the installed one.
- `widget-release-update.ps1`: the hourly release updater (its task runs every hour from 1 hour after the install),
  shared byte for byte with every Solarity widget (the copy in `Solarity-AI/system-stats-widget` `windows/`); never
  edit it here. `tests/widget-release-update-test.ps1` is its shared test (no network, no Task Scheduler change), run
  by the `install` section. `tools/release-update.ps1` holds
  the installer's call to it (`Register-ReleaseUpdate`, 3 tries on a locked file) and `Invoke-OutsideSandbox`
  (from an app sandbox, `install.ps1 -TaskLog` re-runs once through a temporary scheduled task); `uninstall.ps1` runs its `-Unregister`.
- `tools/package.ps1`: builds `dist/machines-widget.zip`, `SHA256SUMS.txt` and `release-notes.md` (dist/ is ignored).
- `install.ps1`, `uninstall.ps1`, `Install Machines Widget.cmd`: install on the owner's PC. Agents never run them. The
  widget's right-click menu turns the scheduled task on and off (Start with Windows) and runs the `uninstall.ps1` that
  `install.ps1` copies next to the exe; its Refresh every, alert, snooze, compact and every-taskbar choices are saved
  in `settings.txt` (with the all-machines list's search, filters and sort), the alert state in `alerts.json`; the
  machine list in `config.json` and the uptime rows in `history.json`. Test modes never read any of these files.

## CI and release

- `.github/workflows/ci.yml` runs `tools/privacy-check.sh` (with the `MW_PRIVATE_WORDS` secret when configured) on every
  pull request (`ubuntu-24.04`) and runs the verify command on every pull request that changes more than Markdown,
  `docs/` or `LICENSE`, on a GitHub-hosted Windows image (`windows-2025`): the repo is public, so pull request code
  never runs on an owner machine, and checkout keeps no token (`persist-credentials: false`). `release.yml` (pushes
  to main and tags) runs on the same image. The `package` section checks every workflow. Still run the verify locally first.
- Release: the project skill `.claude/skills/release-machines-widget/SKILL.md` has every step (the version lives in
  `Program.Version`, `.github/ISSUE_TEMPLATE/bug.yml` and `tests/fixtures/ux.expected`). The release files come from
  `powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1 -Version <x.y.z>`.

## See a change

- The verify run leaves PNGs of the pill, card, menu and extended view (dark and light, laptop and monitor scale)
  from fixed sample data in `tests/out/render/`; open them to check a UI change.
- After a deliberate change to what a test mode prints, the run writes what it got to `tests/out/<name>.txt`
  (`plan-*.txt`, `ux.txt`, `strip.txt`): copy it over `tests/fixtures/<name>.expected`, read the diff, run the
  verify again. For a colour rule, add or change a line in `tests/fixtures/levels.txt`.

## Changelog

- Every user-visible change adds 1 plain-words line under `## Unreleased` in `CHANGELOG.md`; a release renames that
  heading to `## <version> (<date>)` and `Program.Version` in `src/MachinesWidget.cs` follows it.

## Rules

- Line endings follow `.gitattributes`: CRLF for `.cs`, `.ps1`, `.cmd`; LF for `.jsonl` and `.expected`.
- Never commit `tests\out\`, `dist\`, `*.exe` or `*.pdb` (all in `.gitignore`).
- Fixtures are synthetic: no real host names, machine names, IPs, user names or credentials. The pill matches the
  System Stats widget's size (`Painter.PillH`, `PillLabelPx`, `PillValuePx`, `PillBarH`; the self-test checks them).
- Agents never ssh to the real machines and never run the installed widget against them; use the test modes.
  `--render`, `--render-focus` and `--render-details` are live modes, not test modes: they ssh to every machine and
  call Olympus with the owner's token. Agents never run them (`.claude/settings.json` denies them); `--render-sample`
  is the offline one.
- No keyboard shortcuts anywhere.
- Clock times on screen go through `UsageInfo.Clock` (this PC's zone live; US Central in the test modes, the zone the
  fixtures were written in), never `ToLocalTime()`, so the tests pass on a machine in any zone. The `ux` section checks it.
- Data pages: a page whose list or table can grow past about 20 items ships with every data operation that fits its data: search, filters, sorting, grouping, paging or "show more", a count ("12 of 340"), bulk actions and filter state kept in the address; check this whenever such a page is built or changed.

## Shipping

- 1 issue per piece of work, then a branch `feat/<issue>-<slug>` or `fix/<issue>-<slug>`.
- Before a pull request: the full verify run, and `sh tools/privacy-check.sh` (fails on tokens and Windows user
  folders in tracked files; prints `privacy-check: clean`).
- Commit subjects `feat: … (#<issue>)` or `fix: … (#<issue>)`; the pull request follows
  `.github/pull_request_template.md`: `Fixes #<issue>` and the verify command's last line under How verified.
- Squash merge.

## Work tracking

Every piece of this repo's work is a GitHub issue in this repo, and every issue lives in exactly 1 of its 2 projects; no other repo's work goes there.

- **[Machine Fleet Status Widget · Product](https://github.com/orgs/Solarity-AI/projects/126)**: Epic → Feature → User Story → Task or Bug. **[Machine Fleet Status Widget · Testing](https://github.com/orgs/Solarity-AI/projects/127)**: Test Plan → Test Suite → Test Case, and Test Plan → Test Run → Test Execution. Each project's README explains its fields and views.
- Type is the org issue type, and every title starts with it ("Bug - Login fails"; a scheduled job adds it within 15 min). Priority, Severity, Effort, Start date and Target date are org issue fields; Status, Area, Worked by, Hours and Week are project fields.
- Code: `node ~/.local/bin/ai-ship.mjs` files the issue, branch and PR. Work outside the repo for this product (servers, cloud, configs) is still filed here as an issue and closed with what was done.
- Set Priority (Urgent, High, Medium, Low, Later) and a parent on every new issue; an issue with neither lands in the 📥 Inbox view.

<p align="center"><a href="https://solarityai.com"><img src="docs/assets/solarity-ai-logo.png" alt="Solarity AI" height="44"></a></p>

# Machines widget

**Live demo:** https://solarity-ai.github.io/hephaestus-machine-fleet-status-widget/

<!-- solarity-loc:start -->
![~8,900 lines of code](.github/badges/lines-of-code.svg)
<!-- solarity-loc:end -->

A narrow taskbar pill (Windows 11) that shows the state of your computers at a glance, and what each one is doing.
Click a machine on it for a card with that machine's details. The machines come from your own `config.json`: nothing
about a real machine is built in.

**Show more details** opens every machine's day in 1 window:

![Show more details with 4 machines, drawn by --render-sample from fixed sample data](docs/details.png)

```
( ATLAS | IRIS | SELENE | NYX )
    89  |  40  |   –    |  –
  ▬▬▬▬  | ▬▬▬  | ╍╍╍╍╍  | ╍╍╍
```

A capsule the size of the System Stats (HW) widget's pill: 34 DIP tall, 8 DIP side padding, its fonts and its 2.6 DIP
bar. Each cell is 1 machine: its full name in caps (HW's 8.6 px label), today's score (HW's 13 px value, in the
score's colour; "–" when there is none) and its state bar, the cell softly tinted by the state. A cell is only as wide
as its name or score. Without scores the name takes the value row.

## Start with 1 command

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-tests.ps1 -Only render
```

On a fresh clone in Windows, this builds a test copy of the widget with Windows' own C# compiler, draws the pill, the card
and the other views from fixed sample data into `tests/out/render` and checks their sizes. It does not install the widget.
Which claims of this page have a test: [what is proven](docs/what-is-proven.md).

## Colours

Each machine uses 1 of 3 colours. Working has a solid mark with a soft glow. Idle has a solid
mark. Offline has a dashed mark and a dimmed name.

| Colour | State | Meaning |
| --- | --- | --- |
| green | working | reachable, and at least 1 of these: a job runs there now (a [plan feed](#plan-feed) at most 15 min old says so, or without one the check itself counts a `claude -p` run), a continuous integration check runs on 1 of its runners, or it wrote a plan draft in the last 15 min; without a listed job the reason stands beside the state, such as "1 CI check running" or "plan draft 6 min ago" |
| yellow | idle | reachable, and none of the 3 is known; the reason stands under its name, such as "No running job or CI check", "No running job, CI checks unknown" or "Cooling, next check at 22:40", and beside the state why no job runs, when the plan feed tells ("no job waiting", "sign-in needed", "no AI account") |
| yellow | no data | reachable, none of the 3 is known and the plan feed says nothing current about it (without a `planFeed` it says idle) |
| red | offline | ssh fails, the check did not answer within the 45 s round, or a [tablet](#a-tablet)'s debug bridge does not reach it |

The `local` machine is this PC, so it is never red. A machine no check has reached yet says "not checked yet", in grey.
Problems (gh or Claude Code signed out, a disk or memory at 90 % or more, CPU at 90 % or more for 5 min, a running job 2 h or more past its ETA, battery under 30 % off AC) are listed in the card and marked by an amber dot on the pill without changing the state colour (a heartbeat more than 6 min old shows its own badge in the card). Busy GitHub Actions runners are shown in the card and
do not count as working. On a Mac the memory rule uses macOS's own free-memory level (`kern.memorystatus_level`),
because the heartbeat counts the file cache as used memory.

## The card

The card opens when you click the pill (never on hover) on the machine you clicked; while it is open it follows the
machine under the pointer: that machine is shown in full, with every running job, and the others show only their name line, any problems and
their first running job ("+2" when there are others). What a tile has no room for is counted at the end of the line under its
name ("+3 more"; on a narrow tile "…" at its end or its start); point at that line to read it.
Click the pill again, or anywhere outside the card, to close it.

A title row with the count per state and a strip with one segment per machine, then one tile per machine, with a rail
in its state colour (an offline tile's stale numbers are dimmed):

- a badge with the mark `config.json` names (`icon`: `bolt`, `visor`, `prongs`, `sun` or `sword`; else the name's
  first letter) tinted by the state, name, OS, battery or AC, uptime, when Olympus last heard from it ("seen 2 min ago") and the state as a chip
- any problem in plain words, as a tinted callout (shown for every machine, in focus or not)
- CPU, RAM and disk as small meters (a meter turns yellow at the 90 % problem level for RAM, disks and sustained high CPU); a tablet has battery,
  RAM and disk. A value that was not read says "no reading" over an outline, never 0
- Claude Code: signed in or out, the number of running `claude -p` runs and of `claude` processes
- each running job of the plan feed: title, repo, ETA ("late" once it has passed; 2 h or more past ETA also raises a problem), account, model and thinking mode, and
  its passed checks with a progress bar ("3 of 5 checks")
- gh signed in or out, Docker containers and runners (from the ssh probe's `docker ps` when Olympus has no Docker
  line), GitHub runners online and busy. While `~/.local/state/gh-calls/reserve.json` says that fewer than 1,000 GitHub
  calls are left before the reset, and after a failed read, the last runner list stays up to 60 minutes, also after a restart, with its
  time ("4/4 up · 1 busy at 21:40"); the last line of the card then says "GitHub's hourly calls are short until 22:10", and a failed gh sign-in check of that time is not believed
- compute pool: the job it runs (repo#issue or idle), its pace against the target and its seat
- a stale or missing heartbeat as 1 small badge in the head

A machine renamed in `config.json` keeps its past: list the old name under `former`, and heartbeats, history and
alerts under either name count for the same machine. A machine taken out of `config.json` is no longer shown; its old
uptime rows are ignored until they age out.

Each tile is closed (its verdict, its hardware in 1 line and 2 to 4 numbers) or open (everything); click a tile to switch it. The card opens as
many as fit, working machines first, and an offline machine is 1 short text: when it was last seen, why it is offline and its last readings.

When Olympus does not answer, a callout above the footer says so, and the hardware comes from the widget's own check. The
footer says "Checking now…" while a round runs (also right after Refresh now) and adds the result's age, as in
"Updated 14:02 (7 min ago)", once it is 3 min old. The card and the right-click menu follow the Windows light or dark
theme, and the card shrinks the list of running jobs to fit the screen.

## Show more details: every machine's day

The **Show more details** button at the bottom of the card (also the first item of the right-click menu) opens the
extended view: a window, maximized on the pill's monitor, with 1 card per machine in 2 columns. The cards have 1 size and
fill the window; with an odd number of machines the last card takes its whole row. A card shows, from top to bottom:

- **Head:** name, state, operating system, power and uptime; its problems in 1 line; then CPU, RAM, disks and the
  5-hour limit of its Claude account as bars (the limit green under 70 %, yellow from 70 %, red from 90 %); a tablet has
  battery, RAM and disk
- **1 line of facts:** when the 5-hour limit resets, why there is no score, Docker, CI runners, pool jobs, `claude -p` and
  work-hours runs, and the uptime of the last 15 days
- **AI accounts:** 1 chip per account, filled with the number of its running jobs while it is active ("1 late" for a job
  past its ETA), an outline when it is ready, "sign-in needed" when it is not
- **Today** and **Last 24 h:** today's score, the jobs that succeeded, failed, run and wait, then the success and failure rate
- **Show how the score was made:** a click on these words shows 6 lines above the day plan (Value, Method, Sample,
  Period, Confidence, Proof), a 2nd click hides them. The words are there when the dashboard sends all 6 texts with the
  score (`detail`, each 1 to 400 characters)
- **Day plan:** today's jobs, running first, then waiting, failed and succeeded, each by ETA: title, repo, account, model,
  thinking mode, ETA and result ("3 of 5 checks", "passed 14:02", "failed: late, still running"). Jobs that do not fit
  stand behind a "+N more" row; a click on it opens the whole plan, and the view then scrolls

The accounts, counts and jobs come from the [plan feed](#plan-feed); without one these parts say "no plan feed", with one that
does not know the machine "no data", and
with one older than 15 min running jobs turn grey and active accounts are only outlined. The view is drawn up to 1.5
times larger while every job still fits. On a low card (5 machines on a small screen) the bars move into the head and
the line of facts is left out, so more jobs show. What the head has no room for (the reason, "seen …", a reading) stands at
the end of the line of the accounts or of the last 24 hours, or in a line of its own; it never goes without a sign.

The 5-hour limit comes from each machine's own `claude -p "/usage" --no-session-persistence` (a command of
Claude Code itself), re-read every 5 min per machine with a 40 s timeout, all the time (also while the view is closed, so
it opens on current numbers), and kept in `usage.json` next to `status.json` across restarts. On a Mac, where that
command over ssh prints only a cost summary, it comes from the Claude usage widget's
`~/Library/Application Support/ClaudeUsageWidget/reading.json`. A failed read keeps the last numbers. This check's own
`claude -p /usage` is never counted as a `claude -p` run.

The work-hours runs (`node ~/.claude/hooks/work-hours.js status <id>`), run times and containers are collected only while
the view is open (every 60 s, over the same ssh path: the Unix probe gets a `work` argument, Windows machines a second
`-EncodedCommand` call beside the main probe, since the main one has no room left under cmd.exe's limit). A failed work
check never marks the machine offline.

The card and the extended view show the **uptime of the last 15 days** per machine: 15 bars, one per day (oldest left, today right),
each filled to the share of that day the machine was reachable (green from 95 %, yellow from 80 %, red below; grey
when unknown), with the 15-day total. The widget writes a row to `history.json` when a machine's state changes and
at most every 5 min otherwise; a row counts for at most 15 min, so time with the widget closed or this PC asleep is
unknown, not offline, and a day with less than 15 min on record shows grey.

## Show all machines

**Show all machines** (right-click menu) opens a resizable list window with one row per machine: name, state (whole), score, OS,
last seen, running jobs, CPU, disk, 15-day uptime and problems. Search matches the name, code, OS, state,
problems, running jobs and busy runners; the State filter keeps working, idle, no data or offline machines, the OS filter Windows, Linux, macOS or Android; a column
title sorts by it (names A to Z; numbers largest first, missing ones last). It says how many match ("3 of 5
machines"), updates with every round, and keeps the search, filters and sort in settings.txt. Double-click a computer to open a terminal on it.

## config.json: which machines to show

No machine is built in: this repo is public, so every machine name, ssh alias, seat, runner name and address comes
only from `config.json` in `%USERPROFILE%\.local\state\machines-widget`. With no `config.json` the widget shows this
PC alone, under its Windows name. **Edit config** (right-click menu) creates it from the example (also written there as
`config.example.json`, a made-up fleet) and opens it:

```json
{
  "machines": [
    { "name": "Atlas", "code": "AT", "kind": "local", "os": "Windows 11 Home", "seat": "kronos", "former": ["Kronos"], "icon": "bolt", "runners": ["atlas-", "build-pc-"] },
    { "name": "Build box", "ssh": "build-box", "kind": "unix", "os": "Ubuntu 24.04" },
    { "name": "Echo", "kind": "android", "via": "Build box", "device": "echo-tablet:5555", "os": "Android 16" }
  ],
  "runnerSources": ["orgs/example-org", "repos/example-org/demo-app"],
  "scoresUrl": "https://dashboard.example.com/api/scores/today",
  "planFeed": { "machine": "Build box", "path": "~/plan-feed.json" }
}
```

Each machine needs a `name` (up to 20 characters, shown in full on the pill) and an `ssh` host alias, unless `kind` is
`local` (this PC, at most 1) or `android` ([a tablet](#a-tablet)). `code` (1 to 3 letters or digits, used in the log) defaults to the first 2 letters,
`kind` (`local`, `win`, `unix` or `android`) to `unix`. `seat` is the compute-pool seat (the dashboard's id for its score),
`former` the names it had before, `icon` its badge mark and `runners` the name prefixes of its GitHub and Docker
runners. `id` and `host` (both optional) are other names the plan feed may use for it. `runnerSources` lists the GitHub runner lists to read (`orgs/<org>` or `repos/<owner>/<repo>`) and
`scoresUrl` the dashboard's day-score address, `planFeed` the [plan feed](#plan-feed)'s file, and `registerUrl` (`https://…`) or `registerPath` (a local `machines.json` file) the 1 machines register that groups devices into PC, Tablet and Phone (with counts, empty groups omitted, unlisted devices last under "Not in the register", and the last good copy kept in `machines-register.json` when unreadable); leave any out to skip it. 1 to 8 machines fit the pill. The widget
checks the file every 5 s and before each round and uses a saved change at once. A file it cannot read or parse keeps
the last good list and shows the reason in the card, for example "config.json: … (still using the last good config)".

### A tablet

A tablet has no ssh server, so the widget reads it through the Android debug bridge (adb) of a computer in the list. Its
entry in `config.json` has:

- `kind`: `android`
- `via`: the `name` of the computer that holds the debug bridge (this PC, or a Windows, Linux or macOS machine of the list)
- `device`: the tablet's name there, as `adb devices` prints it on that computer (letters, digits, spaces and `. _ : - ( )`)
- `bridgePort` (optional): the port of the debug bridge on that computer, when it is not 5037

Its `os` defaults to `Android`, it needs no `ssh`, and the plan feed's file cannot be on it.

Connect the tablet to that computer 1 time yourself: `adb devices` must list it as `device`. In every round the widget asks
the running debug bridge for 4 readings: battery (`dumpsys battery`), memory (`/proc/meminfo`), storage (`df -k /data`) and
uptime (`/proc/uptime`). It reaches the bridge through ssh (`ssh -W 127.0.0.1:5037 <alias>`, so the ssh server there must
allow TCP forwarding, as OpenSSH does by default) and never runs the adb program: it does not start, stop or restart the
bridge and does not pair. It does not read files, apps, messages or accounts of the tablet.

A tablet shows battery, RAM, disk, whether it charges, its uptime and its jobs from the plan feed. It has no CPU load,
heartbeat, Claude Code sign-in, 5-hour limit, Docker or CI runners, and no terminal in the menu. When it does not answer it
is offline, every value says "no reading" and the card says why:

| The card says | What to check |
| --- | --- |
| not connected to the debug bridge on Build box | the tablet is off or outside the network, or `adb devices` lists it under another name |
| it has not approved the debug bridge on Build box | the question "Allow USB debugging?" waits on the tablet |
| the debug bridge on Build box lists it as offline | the connection hangs: unlock the tablet or connect it again |
| the debug bridge on Build box did not answer | the bridge does not run there (`adb start-server` on that computer starts it), or it uses another port (`bridgePort`) |
| ssh to Build box failed (…) | that computer, or its ssh access |

The tablet counts as offline in the uptime bars and the alerts also while that computer or its debug bridge is off.

## The menu and the alerts

Right-click the pill or the card for: Open a terminal on <machine> (on that machine's cell, or the card showing it;
Windows Terminal running `ssh <alias>`, not on this PC or a tablet), Show more details, Show all machines, Refresh now (also re-checks sign-in), Open Olympus Machines, Open the log, Edit config, Open the data folder,
Reset position, Start with Windows (on or off: the scheduled task that starts the widget at sign-in and every 5 minutes), About (shows the version), Uninstall (asks first, then runs the installed uninstall.ps1), Close until the next sign-in. Refresh every sets how often the machines are checked: 1, 2, 5 or 10 minutes (1 minute by default; saved in settings.txt). Drag the pill to move it; Reset position puts it back to the left of
the other taskbar pills.

Offline alerts: when a machine's checks have failed for 10 minutes (Alerts sets 5, 10, 15 or 30), Windows shows a
notification ("Selene is offline", or "2 machines are offline"), once per outage. A machine that was never checked
and this PC never alert. **Alerts** turns them off and on and has **Send a test alert**; **Snooze alerts** holds them
for 1 hour or until tomorrow morning (the menu then says "Snoozed until …" and has Resume alerts now, and the card
says "Alerts snoozed until …"). **Compact pill** shows only the state dots. **Show on every taskbar** (on by default)
puts a copy of the pill on each other monitor's taskbar; a click and the menu work there too, but only the main
pill can be dragged. All of these are saved in settings.txt.

## Plan feed

Each machine's AI accounts, its jobs of today and their results come from 1 JSON file, the plan feed. Any job of yours can
write it; the widget only reads it. This section is the 1 place that defines it (version 1).

`planFeed` in `config.json` says where it is: `{ "path": "<file on this PC>" }`, or
`{ "machine": "<a machine of the list>", "path": "<file on that machine>" }`, read inside that machine's normal ssh check.
A path may start with `~` (the home folder) and, on Windows, hold `%NAME%` variables.

```json
{
  "schema": 1,
  "generatedAt": "2026-11-22T05:57:00-06:00",
  "machines": [
    {
      "id": "atlas",
      "lastDraftAt": "2026-11-22T05:50:00-06:00",
      "cooling": false, "nextCheckAt": null,
      "accounts": [ { "name": "Account A", "ready": true, "active": true } ],
      "jobs": [
        { "id": "J1", "title": "Plain words, at most 60 characters", "repo": "demo-app",
          "account": "Account A", "model": "Model name", "effort": "max",
          "start": "2026-11-22T05:20:00-06:00", "eta": "2026-11-22T07:00:00-06:00", "end": null,
          "state": "running", "checksPassed": 3, "checksTotal": 5, "note": "" }
      ],
      "day": { "planned": 9, "succeeded": 3, "failed": 1, "running": 2, "waiting": 3 },
      "last24h": { "succeeded": 7, "failed": 2 }
    }
  ]
}
```

- `id`: the feed machine is the one whose `id`, `name` or `host` in `config.json` is the same, upper or lower case (its
  ssh alias counts as its host).
- `accounts`: `ready` = the account can start a job on that machine now; `active` = it runs at least 1 job there now.
- `lastDraftAt` (optional): when the machine wrote its last plan draft. At most 15 minutes ago, it counts as working. Without
  the key the widget says nothing about drafts; a text that is no time, or a time still to come, shows as "plan drafts unknown".
- `cooling` (optional): `true` while the machine gets no new work because it is hot; `nextCheckAt` (optional): when it is looked
  at again. An idle machine then says "Cooling, next check at HH:mm", or "Cooling" without a time or with one that has passed.
- `state` is 1 of `waiting`, `running`, `succeeded` and `failed`. The feed decides it and the widget shows it as it is:
  - succeeded: every acceptance check passed and `end` is at or before `eta`;
  - failed: a check failed, the job ended blocked or in error, or `eta` passed before every check passed. A job that passes
    later stays failed, with the `note` "passed late HH:mm"; a job still running past its `eta` is failed, with the `note`
    "late, still running", and still counts as running there.
- `day` counts the jobs whose `eta` falls on today's local date; `last24h` counts the finished jobs whose `eta` fell in the
  last 24 hours.
- Times are ISO 8601 with an offset; a time without one counts as UTC. Unknown fields are ignored; a missing field shows as "unknown", never as 0.

Without the key the widget says "no plan feed"; with a file that cannot be read or is not a version 1 feed, or for a machine
the feed does not list, it says "no data". Everything else works as before. A feed older than 15 minutes keeps its last rows, says
"plan data is N min old" and no longer makes a machine count as working; a running CI check or `claude -p` run still does.
A runner list that was not read, or only in part, or a runner that went offline during a check, shows as "CI checks unknown" and never as "no CI check"; a kept list shows what it had, with its time ("0 runners busy at 21:40"), and never makes a machine green. While the feed's machine does not answer, the
last feed stays and grows old.

## Data sources

Collected inside the widget on a background thread every 60 seconds (or the Refresh every setting), all machines in parallel, so no console window
ever appears. The widget runs at normal priority (Task Scheduler's default is below normal, which under full CPU load
held each probe's start up):

1. **Olympus heartbeats** (hardware, Docker): the `olympus_machines` MCP tool at the address and with the Bearer
   header Claude Code already keeps in `~/.claude.json` (`mcpServers.olympus`). This PC's hardware comes only from here.
2. **Hardware over ssh** on every other machine: CPU load over 1 s, memory, disks, power and uptime, so a machine that
   sends no heartbeat shows them too. A heartbeat at most 6 min old wins; the check fills what it does not have. An
   account without administrator rights is enough: Windows is read with .NET and `GetSystemTimes` (no WMI, no performance
   counters), Linux with `/proc`, `/sys/class/power_supply` and `df`, macOS with `top`, `sysctl`, `pmset` and `df`.
3. **Tablets**: battery, memory, storage and uptime through the debug bridge of another computer ([a tablet](#a-tablet)).
4. **Process counts and the plan feed**: a probe over ssh (Windows OpenSSH, `BatchMode`, 10 s timeout) on
   every other machine, and a local check on this PC: the number of `claude` processes and of those whose arguments
   include `-p` or `--print`, and on the `planFeed` machine the feed's file. No transcript is read.
   Windows machines get the whole probe inside `powershell -EncodedCommand` (never on stdin: Windows OpenSSH
   sometimes never passed on the end of stdin, and PowerShell then waited for it forever); Unix machines get it on
   stdin through `sh -s`.
5. **Sign-in state** every 10 minutes per machine (and on Refresh now): `gh auth status -h github.com` (exit 0 = signed
   in) and `claude auth status` (`loggedIn`).
6. **GitHub runners**: `gh api` on this PC for the runner lists `config.json` names (`runnerSources`), mapped to
   machines by name prefix. When it fails, the last good list stays up to 60 minutes; none is read when none are listed.
   An unchanged list (HTTP 304) costs no call.
7. **Today's score** (optional) every 5 minutes: `GET` the `scoresUrl` from `config.json` (the company dashboard),
   matched to each machine by its `seat`, else its name. See
   [Today's score](#todays-score).

## Today's score

Once a read token is saved, the pill's value row shows each machine's 0–100 productivity score for today, under its
name and over its state bar, in the score's colour (80 and up green, 50–79 amber, under 50 red), and the card's tile head shows
"Score N" at every width and text size; the company dashboard lists its 6 parts (shipped work, busy time, AI pace, quality, CI service, health). A
machine the dashboard has no score for, a refused token, a failed read or a score older than 15 minutes shows "–", never
0; the reason is in `widget.log`.

Save the dashboard's read token on this PC; it is encrypted for this Windows user (DPAPI)
in `score-token.dat`:

```powershell
node ~/.local/bin/read-secret.mjs | & "$env:USERPROFILE\.local\state\machines-widget\MachinesWidget.exe" --save-score-token
```

An empty input removes the token, and the pill shows the names alone again. Without a token the widget never calls the
dashboard.

## Install

Double-click `Install Machines Widget.cmd`, or run in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File "<repo folder>\install.ps1"
```

It builds `MachinesWidget.exe` with Windows' own C# compiler (nothing is downloaded) into
`%USERPROFILE%\.local\state\machines-widget`, registers the scheduled task "Machines Widget" (at sign-in and every
5 minutes, so it comes back if it stops), and starts it.

An update is safe: the new build is made next to the installed one and must pass its offline self-test
(`MachinesWidget.exe --selftest <report>`, written to `selftest.txt`) before it replaces anything. The installed exe is
kept as `MachinesWidget.old.exe` until the new one starts and reports in within 90 s; if it does not, the previous
version is put back and restarted.

Release updates: after a good install, the installer turns on an hourly check, the first 1 hour after the install
(the per-user task "Machines Widget release update", run by `widget-release-update.ps1`, the same file in every Solarity
widget). It asks GitHub for this repo's latest release and, only when it is newer than the installed version, downloads
`machines-widget.zip`, checks it against `SHA256SUMS.txt` and runs its `install.ps1`, which keeps your settings. A check
missed while the PC was off or asleep runs at the next sign-in or wake. Log: `%LOCALAPPDATA%\Solarity\widget-updates\machines-widget\update.log`.
The uninstaller turns it off. Run from an app sandbox (such as the Claude desktop app's shell), the installer re-runs itself once through a
temporary per-user scheduled task outside the sandbox, shows that run's output and removes the task, so the check is
turned on there too.

A release download is built with `powershell -ExecutionPolicy Bypass -File tools\package.ps1`: `dist\machines-widget.zip`
(source, installer, release updater, README, CHANGELOG, LICENSE), `dist\SHA256SUMS.txt` and `dist\release-notes.md`. It checks that
`Program.Version` matches the newest CHANGELOG heading. Check a download with `Get-FileHash .\machines-widget.zip`.

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File "<repo folder>\uninstall.ps1"
```

## Files

| File | What |
| --- | --- |
| `%USERPROFILE%\.local\state\machines-widget\status.json` | the last result: every machine's level (green, yellow or red), status (working, idle or offline), state (its words on screen, "no data" too), `idleReason` (null unless yellow), problems, hardware, `runningJobs` and `planWarning` (null: no fresh plan feed), sign-in and runners, and `work` (work-hours runs, `claude -p` run minutes, containers; null while the extended view is closed) and `claudeUsage` (5-hour and weekly limits, reset times, account, sync time) (no secrets) |
| `%USERPROFILE%\.local\state\machines-widget\usage.json` | the last Claude Code usage reading per machine, so a restarted widget shows it at once |
| `%USERPROFILE%\.local\state\machines-widget\runners.json` | the last good GitHub runner list of each of the `runnerSources` with its time (runner name, status and busy only), so a restarted widget still has it |
| `%USERPROFILE%\.local\state\machines-widget\widget.log` | one line per refresh (changes in full, otherwise "unchanged"), plus a "slow round" line with each part's start and duration when a round takes over 15 s; rotates to `widget.log.1` at 512 KB |
| `%USERPROFILE%\.local\state\machines-widget\settings.txt` | the dragged position, the refresh interval, compact pill, every taskbar, alerts on or off, the alert time and the snooze end |
| `%USERPROFILE%\.local\state\machines-widget\alerts.json` | when each machine went offline and which outages were already alerted, so a restart does not alert twice |
| `%USERPROFILE%\.local\state\machines-widget\closed.txt` | written by "Close until the next sign-in" |
| `%USERPROFILE%\.local\state\machines-widget\config.json` | which machines to show (optional; Edit config creates it); `config.example.json` beside it is a made-up example |
| `%USERPROFILE%\.local\state\machines-widget\score-token.dat` | the dashboard read token for today's score, encrypted for this Windows user (optional) |
| `%USERPROFILE%\.local\state\machines-widget\history.json` | each machine's state rows for the last 15 days, for the uptime bars; a damaged file is kept as `history.json.corrupt` |

## Test

```powershell
powershell -ExecutionPolicy Bypass -File "<repo folder>\tests\run-tests.ps1"
```

It builds a test copy into `tests\out` and checks the plan replay (`--test-plan`) and the 3-state colour rules
(`--test-levels`), and the card rows with a machine in focus, the footer, the right-click menu, the work-check parse
and the extended view's cards, the alert and snooze rules, config.json and plan feed parsing, the uptime history, the all-machines
filters and sort and the menu (`--test-ux`), the strip and other-taskbar
placement (`--test-strip`), against the synthetic fixtures in `tests\fixtures`. It also runs `--render-sample` and
checks that each pill (the compact one too) fits the taskbar and each card fits the screen, runs the installer's
self-test gate and safe swap on stub files in a scratch folder, and builds the release zip into `tests\out\dist`.

`MachinesWidget.exe --render <folder>` collects once and writes `status.json` and PNGs of the pill (plain and
hovered) and the card, dark and light, at the laptop (`laptop-`, 125 %) and monitor (`monitor-`, 100 %) scales;
`--render-focus <folder>` collects once and writes the card with each machine in focus, at both scales.
`--render-details <folder>` collects once with the work check on (waiting up to 45 s for the usage checks) and writes `status.json` and the extended view
(`details-laptop-dark.png`, `details-monitor-light.png`).
`MachinesWidget.exe --render-sample <folder>` writes the same as `--render` from fixed sample data that shows every
state (working, idle with problems, offline after a failed ssh, not checked yet, Olympus not answering), plus
the first-run pill and card, a card squeezed by a short screen, the compact pill, the card while alerts are snoozed,
the right-click menu, the all-machines window (all and filtered) and the pill and card from a 3-machine config.json.

## License

Free to download and use, personally or inside your organization, under the [Solarity AI Use License](LICENSE). Selling, redistributing or publishing modified versions needs written permission from Solarity AI LLC.

---
Made by [Solarity AI](https://solarityai.com) · Always Better.
© 2026 Solarity AI LLC. Solarity AI™ and the Solarity AI logo are trademarks of Solarity AI LLC. Free to use under the [Solarity AI Use License](LICENSE); see [TRADEMARKS.md](TRADEMARKS.md).

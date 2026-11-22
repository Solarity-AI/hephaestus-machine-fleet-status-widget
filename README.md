# Machines widget

A narrow taskbar pill on Zeus (Windows 11) that shows the state of the owner's 5 computers at a glance, and what each
one is doing. Hover or left-click it for a card with the details.

```
Machines
● ZE  ● HA  ● PO  ● HE  ● AR
```

## Colours

| Dot | Meaning |
| --- | --- |
| green | online and idle |
| blue | busy: an active Claude Code session (its transcript changed in the last 15 min) or a busy GitHub Actions runner |
| amber | needs attention: gh or Claude Code signed out, heartbeat more than 6 and up to 15 min old, ssh failing while the heartbeat is fresh, a check still running when the 45 s round ends, a disk or memory at 90 % or more, battery under 30 % off AC |
| red | offline: heartbeat more than 15 min old (or none on record) and ssh fails |
| gray | not known: neither Olympus nor ssh answered (or the first check has not finished) |

Red wins over amber, amber over blue, blue over green. Zeus is this PC, so it is never red.
The collectors send a heartbeat every 5 minutes, so a heartbeat up to 6 minutes old counts as fresh.
On the Mac (Helios) the memory rule uses macOS's own free-memory level (`kern.memorystatus_level`), because the
heartbeat counts the file cache as used memory.

## The card

One block per machine:

- name, OS, state and when Olympus last heard from it ("seen 2 min ago")
- CPU, RAM, disk, battery or AC, uptime
- Claude Code: signed in or out, the number of active sessions and of `claude` processes
- each active session: project, title, how long since it last changed, running subagents, and its current task step
  with "k/n done" (replayed from the session's `update_plan`, `wrap_up` and `TodoWrite` tool calls)
- gh signed in or out, Docker containers and runners, GitHub runners online and busy
- any problem in plain words

The card follows the Windows light or dark theme and shrinks the session list to fit the screen.

Right-click the pill or the card for: Refresh now (also re-checks sign-in), Open Olympus Machines, Open the log,
Reset position, Close until the next sign-in. Drag the pill to move it; Reset position puts it back to the left of
the other taskbar pills.

## Data sources

Collected inside the widget on a background thread every 60 seconds, all machines in parallel, so no console window
ever appears. The widget runs at normal priority (Task Scheduler's default is below normal, which under full CPU load
held each probe's start up by 5 to 35 seconds):

1. **Olympus heartbeats** (hardware, Docker): the `olympus_machines` MCP tool at
   `https://olympus-pantheon.up.railway.app/api/mcp`, with the Bearer header Claude Code already keeps in
   `~/.claude.json` (`mcpServers.olympus`). The token stays in memory; it is never logged or written.
2. **Claude Code activity**: a read-only probe over ssh (Windows OpenSSH, `BatchMode`, 10 s timeout) on Hades,
   Poseidon, Helios and Ares, and a local scan on Zeus. It reads `~/.claude/projects/*/*.jsonl` files that changed in
   the last 15 minutes (subagent files count too) and sends back only the title, working folder and plan lines.
   Windows machines get the whole probe inside `powershell -EncodedCommand` (never on stdin: Windows OpenSSH
   sometimes never passed on the end of stdin, and PowerShell then waited for it forever); Unix machines get it on
   stdin through `sh -s`.
3. **Sign-in state** every 10 minutes per machine (and on Refresh now): `gh auth status -h github.com` (exit 0 = signed
   in) and `claude auth status` (`loggedIn`).
4. **GitHub runners**: `gh api` on Zeus for the Solarity-AI org runners and the Marketing-Max-Engineering and
   olympus-console repo runners, mapped to machines by name prefix. Skipped silently when it fails.

The probe writes nothing on the remote machines.

## Install

Double-click `Install Machines Widget.cmd`, or run in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\atatu\Desktop\Projects\machines-widget\install.ps1"
```

It builds `MachinesWidget.exe` with Windows' own C# compiler (nothing is downloaded) into
`%USERPROFILE%\.local\state\machines-widget`, registers the scheduled task "Machines Widget" (at sign-in and every
5 minutes, so it comes back if it stops), and starts it.

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\atatu\Desktop\Projects\machines-widget\uninstall.ps1"
```

## Files

| File | What |
| --- | --- |
| `%USERPROFILE%\.local\state\machines-widget\status.json` | the last result: every machine's level, state, problems, hardware, sessions, sign-in and runners (no secrets) |
| `%USERPROFILE%\.local\state\machines-widget\widget.log` | one line per refresh (changes in full, otherwise "unchanged"), plus a "slow round" line with each part's start and duration when a round takes over 15 s; rotates to `widget.log.1` at 512 KB |
| `%USERPROFILE%\.local\state\machines-widget\settings.txt` | the dragged position |
| `%USERPROFILE%\.local\state\machines-widget\closed.txt` | written by "Close until the next sign-in" |

## Test

```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\atatu\Desktop\Projects\machines-widget\tests\run-tests.ps1"
```

It builds a test copy into `tests\out` and checks the plan replay (`--test-plan`) and the colour rules
(`--test-levels`) against the synthetic fixtures in `tests\fixtures`. `MachinesWidget.exe --render <folder>` collects
once and writes `status.json` and pill and card PNGs (dark and light) there.

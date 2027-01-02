# Changelog

## Unreleased

## 1.15.0 (2027-01-01)

- When this PC has no network, or every remote check fails in the same round with a network error, the card and Show more details say that this PC has no network, no remote downtime is added to the 15-day uptime history and offline alerts are held.

## 1.14.1 (2026-12-30)

- The last good runner list and its time are now saved in `runners.json` in the widget's state folder, so each machine row keeps its CI runners, with the time of the list, after a restart while GitHub's hourly calls are short and after a failed read. A list over 60 minutes old is dropped; the row then says "CI checks unknown".
- While GitHub's hourly calls are short, the card and the title of Show more details say "GitHub's hourly calls are short until HH:MM" and how old the runner list is. A failed sign-in check of gh from that time no longer shows a signed-in machine as signed out.
- An unchanged runner list no longer costs a GitHub call.
- A machine row with a kept runner list says what that list had, with its time, such as "0 runners busy at 05:38" and "Busy runners at 05:38: atlas-1"; "CI checks unknown" is only for a list that was dropped or not read. The warning about GitHub's hourly calls stands in the last line of the card, so it takes no room from the machines.

## 1.14.0 (2026-12-30)

- A machine is now green when a job runs on it, when a continuous integration check runs on 1 of its runners, or when the plan feed says it wrote a plan draft in the last 15 minutes (new optional key `lastDraftAt`). Without a fresh plan feed, the `claude -p` runs its own check counts are its jobs. A green machine without a listed job says what it does, such as "1 CI check running" or "plan draft 6 min ago".
- An idle machine says why, on the card, in Show more details, in Show all machines and as `idleReason` in `status.json`: what does not run, what is unknown, or "Cooling, next check at HH:mm" (new optional plan feed keys `cooling` and `nextCheckAt`). A runner list that is old or was read only in part, or a runner that went offline during a check, shows as "CI checks unknown", never as "no CI check".
- Every machine shows its score in the hover card and in Show more details at every width and text size ("Score –" when there is none), and Show all machines has a Score column. Nothing gives way to it without a sign: the heartbeat and the reason move into the line below, and "…" stands where a text is missing.
- A working machine on a short card keeps its 5-hour limit and its task as 1 line, and the details of a small screen say the reason, "seen …" and every reading in words.
- 1 state has 1 word in every view: "no data" when the plan feed does not know a machine, "no plan feed" when none is set up, and "not checked yet" in grey, no longer "offline", until the first check.
- A machine that answers but that the plan feed says nothing current about says "no data" instead of "idle", also in the totals and as a State filter of Show all machines.
- An idle machine says why it runs no job when the plan feed tells: "no job waiting", "sign-in needed" or "no AI account".
- Point at a row that cuts or leaves out a text (the heartbeat, a long name, the reason, "seen …") to read all of it.
- No part of a machine leaves its card tile without a sign: the line under its name ends in "+3 more" (where that has no room, "…" stands at its end or its start), and pointing at that line lists what the tile does not show, each of several disks too. A task on the card ends after a whole word and keeps its "+1".

## 1.13.0 (2026-12-29)

- While this PC's GitHub reads pause (`~/.local/state/gh-calls/reserve.json` says fewer than 1,000 calls are left before the reset), the widget asks GitHub for no runner list. It keeps the last one and shows its time, such as `4/4 runners online at 21:40`.
- Unknown command-line flags now exit with an error instead of starting the widget in sample mode, `--save-score-token` with a custom test file no longer writes to the live `widget.log`, toast notifications only emit `http`/`https` launch URLs, startup task XML rejects non-`<Task>` documents, starter config/session marker files are written atomically, and release zip README rewriting strips `./` and keeps `?raw=true` before `#fragment` anchors.
- The hang guard now uses a monotonic clock so system time jumps cannot falsely restart the widget, score token saves are written atomically, `widget.log` collapses embedded newlines, health classification and usage/prompt helpers ignore null or non-finite values, and Unix/Windows compute-pool checks strip carriage returns and isolate locked files.
- `install.ps1` now terminates the widget's full process tree when stopping an existing instance and automatically rolls back to the previous version if registering or starting the scheduled task fails after swapping the executable.
- Renaming a machine in `config.json` now redraws the pill immediately even when state and score stay the same, machine names containing `&` display literally in the right-click menu instead of becoming mnemonics, Show more details scales to its own monitor's DPI, and widget shutdown disposes its timers and process handles cleanly.
- Windows Claude usage checks no longer emit stderr noise when `.claude.json` is absent, Show more details prevents integer overflow in 24-hour job totals and guards null plan/account/note fields, and Show all machines guards null lists and heartbeat badges.
- Hover-card summaries no longer crash when a machine reports running jobs without a matching job list, and card row/text helpers guard null state, OS, Docker, and error strings.
- Dashboard score parts with negative weights or out-of-range point totals no longer corrupt lost-point calculations, `Scores.Apply` tolerates a null error string, transcript prompt parsing skips spaced `isMeta` and `isSidechain` entries, and empty in-progress plan steps no longer show a dangling `next: ` label.
- A running job in a fresh plan feed that is at least 2 hours past its ETA now raises a problem (`Job "<title>" is N h past ETA`) in the card, extended view, Show all machines list, and `status.json`, and marks the machine with the pill's amber problem dot while shorter overruns stay labelled `late` only.
- A machine whose CPU stays at 90 % or more for at least 5 minutes across consecutive checks now raises a sustained high CPU problem ("CPU is at N % for M min"), turns its CPU gauge yellow, and shows the pill's amber problem dot without flagging brief spikes or sleep gaps.
- `config.json` now rejects non-list `"former"`/`"runners"`/`"runnerSources"` values, self-duplicate `"former"` names and `.`/`..` runner segments, Show all machines safely refreshes grouped views without hitting `ListView.TopItem`, `OpenTerminal` validates SSH aliases, the installer self-test gate requires at least 1 passed check, and `uninstall.ps1` steps out of the widget folder before removing it.
- Live-renaming a machine in `config.json` (with `former`) now immediately preserves its 15-day uptime history and offline alert state without restarting, `alerts.json` ignores out-of-range timestamps, and reading `config.json` or state files works while an editor holds them open for writing.
- Tablet debug-bridge timeouts no longer race with socket disposal or send mismatched UTF-8 packet lengths, late-probe checks track each machine individually instead of by short code, empty runner prefixes no longer match every runner, and clicking Show more details or Show all machines restores a minimized window.
- A transiently locked local plan feed file now keeps the last good plan instead of wiping it to "No plan data", live-renaming a machine in `config.json` keeps its cached Claude usage and sign-in state without waiting for a new check, local `.claude.json` reads tolerate concurrent writes, and card/extended-view text helpers guard out-of-range indices and nulls.
- Authenticated Olympus requests no longer follow HTTP redirects, layered window drawing and dialog icons clean up their Windows GDI/icon handles safely, invalid machines-register responses are logged, and `J.StringAt`, `ApplyTablet` and `status.json` saving guard null or malformed entries.
- A remote check that exits 0 without its end marker now reports `"the probe's answer was cut off"` instead of `"exit code 0"`, a transiently locked compute-pool lane file no longer skips remaining local pool files, `.claude.json` account names decode JSON escapes cleanly, and probe/extras parsers guard nulls and negative pace values.
- Looking up helper tools in `PATH` now skips empty entries instead of probing the working folder, saving `history.json` prunes old rows in place without dropping concurrent updates or accepting negative/fractional timestamps, `Hardware.Part` rejects infinite values, and `Text.Cut` respects short limits.
- Windows hardware and work probes now clamp CPU percentages to 0–100, guard unknown battery percentages, and clamp negative process durations, Unix headless checks exclude `--print /usage`, and the machines register also matches entries by `id`, `host`, and `seat`.
- CI now runs `tools/privacy-check.sh` with the `MW_PRIVATE_WORDS` secret on every pull request (including documentation changes), and `tools/privacy-check.sh` safely normalizes trailing newlines or empty `|` separators in the secret word list.
- Olympus event-stream replies now ignore trailing keepalive lines, probe/Olympus error strings mask any token shape, removing the Olympus token clears its cached link, and closing the right-click menu or Show all machines window releases its font handle.
- The release zip's README no longer adds `?raw=true` to non-image HTML `href` links, and a timed-out sandboxed installer re-run now stops its hanging process or scheduled task before returning.
- Cached Claude usage rejects negative or out-of-range numbers, a zero-size memory reading no longer turns a Mac's memory rule invalid or blocks a fallback check, Show all machines search splits tabs and newlines as word breaks, and atomic file saves use unique temporary files.
- Start with Windows XML parsing now prohibits DTDs, the plan feed rejects non-array `accounts`/`jobs` and fractional counts instead of turning them into bogus numbers, and large `ps` day counts or out-of-range plan step indices no longer overflow.
- RAM and disk gauges at 89.6% (which round to "90 %" and show a full warning) now also turn yellow to match the warning, impossible heartbeat numbers stay "no reading", and zero-size disks or null local machine states no longer crash Show more details or drop `status.json`.
- When a check (`ssh`, `claude`, `gh`, `docker`, an offline notification, or the startup scheduled-task command) times out, the widget now terminates its entire process tree instead of only the top-level child so no orphaned background processes remain running.
- Offline alert snooze times now follow the widget's clock zone across daylight saving changes, avoid crashing on spring-forward gap times, and ignore out-of-range timestamps.
- A reachable machine with a problem (such as a disk or memory at 90 % or more, low battery, or a signed-out tool) now shows an amber dot on the pill (and on the compact pill) without changing its state colour.
- Show more details no longer crashes on machines with 6 or more disks or on unseen machines whose state text has no `·` separator.
- A tablet check cut off mid-line on a power reading no longer marks the tablet online, malformed debug-bridge `FAIL` responses report as refused instead of silent, and Unix hardware checks run in the `C` locale so non-English decimal commas never drop CPU or uptime readings.
- SSH checks and tablet debug-bridge tunnels now send a keepalive every 5 seconds (`ServerAliveInterval=5`, `ServerAliveCountMax=2`), so a half-open link fails in 10 seconds instead of stalling the 45-second refresh round.

## 1.12.0 (2026-12-28)

- A machine with no score today now shows `no reading` with the dashboard's reason in Show more details and screen-reader text, matches dashboard scores by machine `id` as well as seat or name, and rejects out-of-range score numbers instead of clamping them to 0 or 100.
- The hover card, Show more details and Show all machines now group devices as PC, Tablet and Phone (with counts, empty groups left out, and unlisted devices last without guessing) from the 1 machines register (`registerUrl` or `registerPath` in `config.json`), keeping the last good copy whenever the register cannot be read.
- Renaming a machine in `config.json` now always keeps its newest cached Claude usage and earliest offline start regardless of key order, `--save-score-token` accepts bare filenames, and HTTP error responses from Olympus or the dashboard are closed cleanly.
- Unlocking `alerts.json` right at the offline threshold no longer sends a duplicate notification, and offline alerts for Android tablets now say "from the debug bridge" instead of "over ssh".
- Out-of-range Unix timestamps in `reading.json` or `usage.json` no longer crash the usage reader or drop cached limits, and non-finite, negative or overflowing probe numbers no longer break `status.json`.
- A starter `config.json` that omits `"os"` on this PC now shows under Windows (not Linux) in Show all machines, `macOS` matches regardless of letter case, and the extended view no longer draws a stray leading `·` when `"os"` is empty.
- A `planFeed` path on Windows that holds a typographic quote (`’`) no longer breaks the ssh probe, `~` only expands as `~/` or `~\`, and `config.json` now refuses duplicate machine names hidden in a later machine's `former` list or control characters in `planFeed.path`.
- A heartbeat, plan feed or score time written without a zone counts as UTC, so a heartbeat that stopped no longer looks fresh for hours; of a machine listed under its old and new name, the newest heartbeat now always wins.
- The 15-day uptime bars split the days at each day's own midnight, so after a daylight saving change the days before it no longer lose or gain 1 hour to their neighbour.

## 1.11.0 (2026-12-28)

- Every computer in the list shows its CPU, memory, disk and power, also one that sends no heartbeat: the widget reads them itself over ssh, and an account without administrator rights is enough. A fresh heartbeat still comes first.
- A tablet can be in the list (`kind` `android` in `config.json`, see README.md): battery, memory, storage and uptime through the debug bridge of 1 of your computers.
- A value that could not be read says "no reading". It never shows as 0 and its gauge never goes away. A closed tile shows the hardware beside the system's name.
- 7 machines fit the card on a 1920 x 1080 screen at 150 % too.

## 1.10.0 (2026-12-27)

- Show more details: a click on "Show how the score was made" on a machine's card shows its value, method, sample, period, confidence and proof (when the dashboard sends them).

## 1.9.0 (2026-12-23)

- The project has a live demo page, a 1-command start and a page that lists which claims have a test.

## 1.8.0 (2026-12-22)

- A machine counts as working when the new plan feed (a JSON file `config.json` names in `planFeed`) has a job running there. The card and the Show all machines list show those jobs instead of Claude Code sessions; the session scan, its timeouts and the weekly limit are gone.
- Show more details is a new view: 1 card per machine, all the same size and filling the screen, with its AI accounts (which are active, which need a sign-in), today's results, the success and failure rate of the last 24 hours and the day plan: every job with its account, model, thinking mode, ETA and result. A plan too long for its card opens with a click on "+N more".
- A machine that replies while a slow sign-in check times out counts as reachable, so it causes no false offline alert.

## 1.7.0 (2026-12-11)

- The widget now checks GitHub for a newer release every hour (was once a day at 00:00) and installs it; the first check runs 1 hour after the install, and a check missed while the PC was off or asleep runs when it is back. An installed widget switches to hourly checks when its next release installs.
- The widget is now under the Solarity AI Use License: free to download and use, personally or inside your organization (it was all rights reserved). TRADEMARKS.md covers the Solarity AI name and logo.

## 1.6.0 (2026-12-10)

- The pill is the System Stats widget's size: 34 DIP tall (38 px at 110 %, was 44 px), its fonts, padding and 2.6 DIP bar. Each cell shows the machine's full name instead of its 2-letter code, today's score under it in the score's colour, and the state bar; cells are only as wide as their name or score. Offline is now a dashed bar.
- No machine is built in any more: names, ssh aliases, seats, former names, badge marks, runner prefixes, the GitHub runner lists (`runnerSources`) and the scores address (`scoresUrl`) come only from your `config.json`. With no `config.json` the widget shows this PC alone. A machine taken out of `config.json` is no longer shown, and its old uptime rows are ignored.
- A reset time's zone label is dropped when it is this PC's own zone (was 1 fixed zone).
- The offline notification now shows for a machine whose name or ssh error holds a typographic quote (’ “ ”) or a control character such as a banner's colour codes; before, Windows refused it and the alert never appeared.

## 1.5.0 (2026-12-09)

- Score view: long score-part reasons, problems, the offline error line and the Containers line wrap instead of ending in "…"; shipped work reads "10 PRs (target 4.5)"; an offline tile is shorter, so the extended view's columns leave less empty room; the pill's "–" score chip is easier to see.

## 1.4.0 (2026-12-09)

- Settings and alerts survive a file another program (a backup or virus scan) held when the widget started: your saved choices and the alert already sent for an outage are read again before the next save, never written over with the defaults.
- Text cut to fit (a card's task step, the saved search, config.json messages, a name's first letter) never cuts an emoji in half, so no box or "?" shows in its place.
- Installing from an app sandbox (the Claude desktop app's shell) now turns on the daily release check too: the installer re-runs itself once through a temporary scheduled task outside the sandbox, shows its output and removes the task.

## 1.3.0 (2026-12-09)

- Release updates: after a good install, the widget checks GitHub every day at 00:00 (task "Machines Widget release update") and installs a newer release by itself, checksum-checked, keeping your settings; the uninstaller turns this off. A check that cannot be turned on is a note, never a failed install.
- Today's score: with a dashboard read token saved (`--save-score-token`), the pill shows each machine's 0–100 productivity score for today as a coloured chip under its code (80+ green, 50–79 amber, under 50 red), the card's tile head shows it too, and Show more details lists the 6 parts with the points each lost. A missing or old score shows "–", never 0.
- Machines have their new names, and heartbeats sent under either name count again, so the false "heartbeat is N min old" and Docker "unknown" lines are gone; a late heartbeat is now 1 small badge in the tile's head. The card packs tiles with 16 px gaps and no holes, shows closed tiles (verdict plus 2 to 4 numbers, click to open) and offline machines on 1 line, adds each machine's pool job, weekly pace and seat, and takes Docker from the ssh probe when Olympus has none. On a big screen the spare room goes to richer tiles (last prompt, runs, containers, uptime, Claude usage) and larger text instead of empty space.

## 1.2.0 (2026-12-08)

- A task list row with no step text says "next step not named yet" (or "all steps done") instead of a bare arrow; in Show all machines the Problems column takes the spare width and a row's tooltip shows its problems whole.
- The card's verdict is larger, on a soft chip; the runner, session and claude -p totals are quieter than the working, idle and offline chips; tiles keep their own height on a tall screen; groups inside a tile have more space between them; the pill's codes are 10 pt over a thicker state bar.
- Hover card: fills the whole screen above the taskbar (was 80% x 80%), with 10% larger text and spacing, so it reads more easily.
- Show more details: opens maximized on the pill's screen and shows the machines side by side in 2 or 3 columns (was 1 column, 900 DIP wide), with 10% larger text and spacing.
- Claude usage meters: the reset time ("Resets Nov 22, 4:00 PM") is no longer cut with "..." when the tile has room.
- Uptime history: a history.json another program held when the widget started (a backup or virus scan) is no longer written over with an empty history; its 15 days are read again and kept at the next save.
- Saved files: settings, alerts, Claude usage and status.json are now written whole (through a temporary file), so a crash mid-write can't leave a half-written file, and a failed read or save of settings now shows in widget.log.
- Install: a failed install that puts the previous version back now prints where widget.log is, and a failed build says the compiler errors are above.
- Menu: the Uninstall confirmation now says "Uninstall" like the menu item, and if the uninstaller can't start it says to run uninstall.ps1 from the repo folder.
- Windows: a hung widget that fails to restart itself now writes why to widget.log.
- Show more details and the pill: a Claude limit over 90% and an offline machine's pill cell no longer tint their background pink; the background stays slate and red marks only the stripe, bar and numbers.

## 1.1.0 (2026-12-07)

- Windows: the card opens only when you click the pill and closes when you click it again (or click anywhere outside); pointing at the pill no longer opens it.
- Windows: a widget whose window stopped responding for 2 minutes now restarts itself (checked every 30 s; right after sleep it never does), since its scheduled task never starts a 2nd copy while the hung one runs.
- Windows: the top strip is now version 4: the CI pill sits at its left edge and stretches to fill the free space, while this pill keeps its own size on the right.
- Windows: a screenshot also no longer hides the top strip, which took every pill on it away for 1–2 s (the strip is now version 3).
- Windows: taking a screenshot (Win+Shift+S or Print Screen) no longer hides the pill for 1–2 s: the Snipping Tool overlay is no longer mistaken for a full-screen app.
- Hover card: Claude limits from an old reading, or kept after a failed check, now say how old they are ("Claude limits from 2 d ago · last check failed") instead of looking current.
- Hover card: disk, memory and battery warnings compare the rounded value the card shows, so "90 %" always warns as full and "30 %" is never called low.
- Hover card: a long last prompt is cut before an emoji, never through the middle of it.
- Hover card: exactly 80% of the screen wide and 80% tall, whatever the content; on a big screen the machine tiles reach down to the foot instead of leaving the card short.
- Top strip: the strip now places every Solarity widget's pill in 1 fixed order, so the machines pill no longer hops left and right or overlaps when another pill changes; dragging it there changes the order.
- Hover card: 80% of the screen wide, like every Solarity widget (was half; no 600-DIP floor), so wide screens get 3 columns of machines.
- Hover card beauty pass: a hero verdict line, tiles with soft shadows, gradients and state rails, section icons, gradient bars, limits panels with a current-value marker, 11 pt minimum text, and red that never tints a surface pink.
- Hover card: half the screen wide (at least 600 DIP) and up to 90 % of its height, with the machines in 2 columns (3 on very wide screens).
- Hover card: each machine shows its state first, CPU, RAM and every disk as meters, Docker, CI runners, its Claude Code 5-hour and weekly limits, and every session with its plan step; sessions are cut to "+N more" only when the screen is too short.
- Hover card: the header shows the totals as coloured chips (working, idle, offline, runners online, sessions running, claude -p runs).
- Brighter family colours in both themes, every text colour at least 4.5:1; DESIGN.md describes them.
- The About link and release download point to the renamed repo, Solarity-AI/machine-fleet-status-widget.
- Right-click menu: Start with Windows turns the widget's scheduled task (sign-in start and 5-minute restart) on and off.
- Right-click menu: About shows the version, Open the data folder opens the widget's folder, and Uninstall removes the widget after asking.
- Right-click menu: Refresh every sets how often the machines are checked (1, 2, 5 or 10 minutes, 1 minute by default) and remembers it.
- The card's footer says the chosen refresh interval.
- The privacy check `tools/privacy-check.sh`, a weekly Dependabot update for GitHub Actions and a bug report form.
- Offline alerts: a Windows notification when a machine has been offline for 5, 10, 15 or 30 minutes (10 by default), once per outage; right-click menu Alerts turns them on or off, sets the time and sends a test alert.
- Snooze alerts: for 1 hour or until tomorrow morning, with Resume alerts now; the card says until when alerts are snoozed.
- Compact pill: the right-click menu's Compact pill shows only the state dots, so the pill takes less taskbar room.
- Show on every taskbar: the pill also appears on the taskbars of other monitors (on by default; turn it off in the right-click menu).
- The installer runs the new build's self-test before it replaces the installed widget, and puts the previous version back when the new one fails or does not start.
- A release download: `tools/package.ps1` builds `machines-widget.zip` with a SHA256SUMS.txt checksum and the release notes.
- config.json: list which machines to show (1 to 8, each with its name, code, ssh alias, kind, OS and runners); the widget reloads it within 5 s of a save, and a broken file keeps the last good list with the reason in the card.
- Right-click menu: Edit config opens config.json (written from the example the first time).
- Uptime, last 15 days: the extended view shows each machine's share of time reachable per day as 15 bars, with the 15-day total.
- Right-click menu: Show all machines opens a list of every machine with search, state and OS filters and sortable columns (state, last seen, sessions, CPU, disk, uptime); double-click a machine to open a terminal on it.

## 1.0.0 (2026-11-25)

First release, Windows 10 and 11.

- Taskbar pill with 1 cell per machine, each in 1 of 3 states: working, idle, offline.
- Hover card per machine: hardware, Claude Code sessions with their current task step, GitHub and Claude sign-in, Docker and CI runners.
- Show more details: all work on every machine, with Claude Code 5-hour and weekly usage and the Claude account.
- Sits in the shared widget strip at the top of the screen; right-click menu with a terminal per machine, Refresh now, Open Olympus Machines, Open the log, Reset position and Close until the next sign-in.
- Windows probes run without stdin and at normal priority; a slow round is logged with each part's timing; leftover probes stop on reinstall.

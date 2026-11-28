# Changelog

## Unreleased

- Right-click menu: Start with Windows turns the widget's scheduled task (sign-in start and 5-minute restart) on and off.
- Right-click menu: About shows the version, Open the data folder opens the widget's folder, and Uninstall removes the widget after asking.
- Right-click menu: Refresh every sets how often the machines are checked (1, 2, 5 or 10 minutes, 1 minute by default) and remembers it.
- The card's footer says the chosen refresh interval.
- The privacy check `tools/privacy-check.sh`, a weekly Dependabot update for GitHub Actions and a bug report form.

## 1.0.0 (2026-11-25)

First release, Windows 10 and 11.

- Taskbar pill with the 5 machines (Zeus, Hades, Poseidon, Helios, Ares), each in 1 of 3 states: working, idle, offline.
- Hover card per machine: hardware, Claude Code sessions with their current task step, GitHub and Claude sign-in, Docker and CI runners.
- Show more details: all work on every machine, with Claude Code 5-hour and weekly usage and the Claude account.
- Sits in the shared widget strip at the top of the screen; right-click menu with a terminal per machine, Refresh now, Open Olympus Machines, Open the log, Reset position and Close until the next sign-in.
- Windows probes run without stdin and at normal priority; a slow round is logged with each part's timing; leftover probes stop on reinstall.

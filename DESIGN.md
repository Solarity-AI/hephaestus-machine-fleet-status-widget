# Machines Widget design

## Brief

- **Who:** the owner, watching a small fleet of their own computers (5 built in, more from `config.json`).
- **When:** at a glance, many times a day, from the taskbar pill; the hover card when something looks off.
- **Decision it helps make:** which machine is working, idle or offline, and is any of them near a limit (disk, RAM,
  Claude Code 5-hour or weekly limit)?
- **Next action:** go to the machine that is offline or full, or open "Show more details" for every session's prompt.
- **Evidence they need:** the state verdict per machine, its hardware, every disk, Docker, CI runners, its Claude Code
  limits and every session with its plan step.

Hardest screen: the hover card on the 14" laptop (1536 x 912 DIP work area) with 5 machines and several sessions each.

## Direction: "Solarity widget family"

The pill and card follow the other Solarity taskbar widgets (CI Widget, HW Widget, AI usage widgets): a dark or light
capsule on the taskbar or the shared widget strip, and a card that opens on hover.

- **Pill:** 1 cell per machine, its 2-letter code over its state bar. Working glows, idle is solid, offline is a hollow
  outline, so state never relies on colour alone.
- **Card size:** the CI Widget's rule: 50% of the work area wide, at least 600 DIP, never wider than the work area minus
  12 DIP a side; at most 90% of the work area high; recomputed for the monitor and DPI it opens on.
- **Grid:** 1 tile per machine, 2 columns from 760 DIP (the laptop included), 3 above 1600 DIP. Tiles are split across
  the columns so the tallest column is as short as possible, keeping the machines' order down each column.
- **Header:** the title, then the totals as coloured chips: working, idle, offline, runners online, sessions running,
  claude -p runs.
- **Tile, top to bottom:** name and state chip (the verdict first); OS, power, uptime and when it was seen; problems
  (yellow, red when offline); CPU, RAM and every disk as meters (label and value over a bar); Docker and CI runners as
  small panels; the Claude Code 5-hour and weekly limits side by side with 70% and 90% marks; every session with its
  plan step and progress, the claude -p run count on the Sessions line.
- **Shrinking for short screens:** spacing tightens first, then the busy-runner names go, then tiles drop their meters,
  panels and limits one at a time (offline first, then idle; never the machine in focus), keeping their verdict,
  problems and sessions; only then are sessions cut per tile as "+N more" (machines out of focus first), and any room
  left is given back 1 session at a time. Lists are cut only after everything else.
- **Focus:** pointing at a pill cell outlines that machine's tile in the link colour and protects its sessions from cuts.
- The heartbeat has no GPU or temperature reading, so the card shows neither.

## Tokens

Colours are roles in `src/MachinesWidget.cs` (`Palette`); components never use raw hex outside it.

| Role | Dark | Light |
| --- | --- | --- |
| Card background | #2A2A40 → #18182A | #FFFFFF → #EEF1F8 |
| Tile | #30304A | #FFFFFF |
| Text / sub text | #F8FAFC / #B4BAD0 | #111827 / #5B6478 |
| Working (mark / text) | #34D399 / #34D399 | #34D399 / #047857 |
| Idle, near a limit (mark / text) | #FBBF24 / #FBBF24 | #FBBF24 / #92400E |
| Offline, over a limit (mark / text) | #F87171 / #FF9494 | #F87171 / #B91C1C |
| Link, focus outline | #93C5FD | #1D4ED8 |
| CPU / RAM / disk meters | #60A5FA / #2DD4BF / #818CF8 | #2563EB / #0D9488 / #4F46E5 |

- Text sits on state tints of at most 24 (dark) or 30 (light) alpha, so every text colour is at least 4.5:1 on the
  card, the tiles and every tint in both themes (a self-test checks it).
- Never pink or magenta: offline is #F87171 red, as in the CI Widget.
- Type: Segoe UI; title 20 px, tile names 16 px semibold, rows 14.7 px, chips and panel values 13.5 px semibold, small
  labels 12.5 px (all at 100%, times the scale).
- Spacing: card padding 16 DIP, column gap 14 (10 tight), tile gap 12 (8 tight), tile text 12 DIP in from its edges.
- Radius: card 12, tiles 10, panels 6–7, bars full.
- Motion: none; the card is drawn ahead, never on the hover path.

## Do and don't

- Do say what each number is ("4/4 up · 1 busy", "30 % of 931 GB"), with units.
- Do keep every session visible when the screen has room; "+N more" is the last resort.
- Don't add keyboard shortcuts, modes or settings nobody asked for.
- Don't put real machine names, hosts or users in screenshots: renders use the invented sample data.

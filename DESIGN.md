# Machines Widget design

## Brief

- **Who:** the owner, watching a small fleet of their own computers and tablets (up to 8, from `config.json`).
- **When:** at a glance, many times a day, from the taskbar pill; the details card (a click on the pill) when something looks off.
- **Decision it helps make:** which machine is working, idle or offline, and is any of them near a limit (disk, RAM,
  Claude Code 5-hour limit), and is its day plan on track (jobs that succeeded, failed or run late)?
- **Next action:** go to the machine that is offline, full or behind its plan, or open "Show more details" for every machine's accounts and jobs.
- **Evidence they need:** the state verdict per machine, its hardware, every disk, Docker, CI runners, its Claude Code
  5-hour limit, its AI accounts and every job with its ETA and result.

Hardest screens: the details card on the 14" laptop (1536 x 960 DIP screen, 1536 x 872 DIP work area under the top strip) with 5 machines and several jobs each,
and on a 1920 x 1080 px screen at 150 % (1280 x 632 DIP work area) with 7 machines, all closed.

## Direction: "Solarity widget family"

The pill and card follow the other Solarity taskbar widgets (CI Widget, HW Widget, AI usage widgets): a dark or light
capsule on the taskbar or the shared widget strip, and a card that opens on a click (never on hover) and closes on the next click.

- **Pill:** the System Stats (HW) widget's size and type (its `windows/src/Render.cs`): 34 DIP tall (the window rounds
  up, 38 px at 110 %), 8 DIP side padding, hairlines from 9.5 DIP. 1 cell per machine: its full name in caps in HW's
  label style (8.6 px bold, Segoe UI Variable Display or Segoe UI, at y 3.7), today's score in HW's value style (13 px
  bold at y 11.6, green, amber or red ink by the score; a muted "–" when there is none) and the state bar at HW's
  2.6 DIP, inset 8 DIP, at y 27. A cell is as wide as its name or score needs plus 6 DIP each side (at least 30 DIP),
  never wider. Without scores the name, as written, takes the value row (13 px). Working glows, idle is solid, offline
  is dashed (a hollow outline does not show at 2.6 DIP) and its name is dimmed, so state never relies on colour alone.
  The compact pill stays dots only. A reachable machine with a problem shows a small amber dot (`4 DIP` in `Palette.DayInk("yellow", dark)`) at the top-right of its cell (`3.8 DIP` above-right on the compact pill), leaving its state colour and cell width unchanged.
- **Card size:** every Solarity widget's rule: the whole work area of the pill's monitor, wide and tall (1536 x 872 DIP on
  the 1536 x 960 laptop, 2560 x 1352 on the 2560 x 1440 monitor), whatever the content, so the taskbar and the pill stay
  visible for the click that closes it; drawn 1.1x larger than the DPI alone (`CardZoom`), so the text, rows and spacing
  read easily; recomputed for the monitor and DPI it opens on.
- **Extended view (Show more details):** a window maximized on the pill's monitor: 1 card per machine in 2 columns (1
  under 1000 DIP), all of 1 size, filling the window with a 16 DIP gutter around and between them; an odd last card takes
  its whole row and shows its plan as 2 tables side by side. A card's order: head, problems, gauges, facts, AI accounts,
  today, last 24 hours, day plan (the height left). Its text is 14.7 px at 100 % and grows up to 1.5x while every job
  fits. The plan's columns are alike on every card; a long title or result wraps, and the rows that do not fit stand
  behind "+N more". A card under 360 DIP holds its gauges in its head and drops the facts. The view scrolls only while a
  plan or a score's lines are opened or a card would be lower than 264 DIP.
- **Extended view, how the score was made:** detail on demand. Today's line ends with "Show how the score was made" in the
  link colour (only when the dashboard sends the 6 texts); a click shows Value, Method, Sample, Period, Confidence and Proof
  between rules above the day plan, long ones wrapped. They take the card's free room first, then make every card taller, so
  they never push a job out of its plan.
- **Extended view, colours:** an active account is filled in the link colour, a ready one has a muted outline, one that
  needs a sign-in an amber outline. A job's state has its own mark and colour: running a dot in the link colour, waiting
  a muted ring, succeeded a green check, failed a red cross; the last 24 hours are 1 bar, green then red. An offline
  card has no wash and every badge is an outline. While the plan data is old, its running jobs are grey and its active
  accounts only outlined; a machine no check has reached yet is grey, not red. Percentages have no space ("78%").
- **Content shorter than the card** leaves its room at the bottom of the tile columns (each tile keeps its own height, never
  stretched to match a taller neighbour; the foot sits at the card's bottom), never between the header and the tiles;
  content that is taller shrinks with the ladder below, jobs last as "+N more".
- **Grid:** 1 tile per machine, 2 columns from 760 DIP (the laptop included), 3 above 1600 DIP, with 16 px between
  tiles across and down at 100% scale (`TileGap`, scaled by the DPI, not by `CardZoom`). Tiles are split across the
  columns so the tallest column is as short as possible, keeping the machines' order down each column; each column's
  free room sits only at its bottom and is never taller than 1 tile row (a self-test checks both screens; `--test-ux`
  prints the extended view's card rectangles).
- **Device groups (PC, tablet, phone):** when `config.json` points to the 1 machines register (`registerUrl` or
  `registerPath`), the hover card, extended view and Show all machines list group machines under headings with counts
  in the order PC, Tablet, Phone (empty groups left out; a device not in the register gets no guessed kind and stands
  last under "Not in the register"). Single-column groups sit side by side where columns allow so short screens fit
  without clipping, and the last good copy stays on disk whenever the register cannot be read.
- **Closed and open tiles:** a closed tile shows its head (name, heartbeat badge, state chip), 1 quiet line with its system
  and its hardware in words ("Windows 11 Home · CPU 12% · RAM 41% · Disk 63%") and 2 to 4 numbers (the 5-hour limit as
  "5-hour 0%", the pool's pace, the running job); a click on the tile opens or closes it. An
  offline machine is its name over 1 line ("seen …", why, its last readings), which wraps on a narrow tile, to at most 4 lines
  (2 when the card is short of room); a longer reason ends in "…" after a whole word, the readings stay.
  Long text never ends in "…" when it fits in 2 or 3 lines: problems, and
  the Containers line to 2 (issue 162). The card opens tiles to fill its room in this order: the
  machine in focus and the user's clicks, then working machines, then idle ones, each kept open only if the card still
  fits without shrinking anything else. Room still left then makes open tiles rich in the same order (last prompt,
  work-hours runs, containers, 15-day uptime, Claude usage and gh sign-in), and after that the content is drawn up to
  1.5x larger (`FillZoom`, in 5% steps) while the columns, the rich tiles and every job still fit; the gaps stay
  16 px.
- **No reading:** a value nobody could read is the words "no reading" in the sub text colour over an outline without a track
  (an empty track would look like 0 %): never 0, never a dash, never a gauge left out, so every tile keeps its 3 columns and a
  gap is seen at once (only a low card of the extended view in a window about 1000 px wide shows as many gauges as fit). A
  closed tile, and a low card of the extended view without room for it 3 times, say it once ("CPU, RAM and disk: no reading").
  Where the value came from (a heartbeat or the widget's own check) is not shown: it changes nothing the owner would do.
- **The line under a name:** system, readings, seat, "seen …", "this PC". A tile too narrow for it drops whole parts from its end,
  never a reading and never half a word. A closed tile names the fullest of several disks ("fullest disk 80%").
- **Nothing leaves a tile without a sign:** what a tile leaves out in any row (a disk, a panel, the containers, a job) is counted at
  the end of the line under its name ("+3 more", or "…" where that has no room; a line that already starts with "…" may have room for
  neither), and the tooltip of that line lists it. A value nobody read counts too ("CI: unknown"). A task ends in "…" after a whole
  word and keeps its count ("Build the nightly… +1").
- **Tablet:** its gauges are battery, RAM and disk; charging and uptime stand in the line under its name. It has no CPU, limit,
  Docker, CI or sign-in rows, not even empty ones. Its state names the computer it is reached through ("idle · via Atlas").
- **Heartbeat badge:** a stale or missing Olympus heartbeat is 1 small chip in the tile's head ("heartbeat 9 min old",
  "no heartbeat"), not a problem line.
- **A row's head, what gives way:** the state chip and the score ("Score 86", "Score –") are always whole. The rest leaves the head
  in this order: the reason beside the state ("no job waiting"), the heartbeat's words, the end of the name ("…"). The reason and the
  heartbeat then stand whole in the line below, in the line that says why a machine is idle, or in 1 of their own. "…" stands where a part is missing; the tooltip of the row has it.
- **A short working tile** keeps its 5-hour limit and its task as 1 line of text, so green has its reason beside it. A working
  machine that lists no job says what it does beside its state ("1 CI check running", "plan draft 6 min ago").
- **1 state, 1 word:** "no data" (the plan feed does not know the machine), "no plan feed" (none is set up), "not checked yet"
  (grey, never "offline"). The words are the same on the card, in the extended view and in Show all machines.
- **Where the score stands:** in the head of the card, first in the "Today:" line of the extended view, a column of its own in Show all machines.
- **Names:** every shown name, ssh alias, seat, former name and runner prefix comes from the owner's `config.json`;
  the repo is public and names no real machine. Samples, tests and screenshots use a made-up fleet (Atlas, Iris,
  Selene, Nyx, with Forge, Rhea and the tablet Echo in the tests).
- **Pool row:** a machine that runs compute-pool jobs shows its job (repo#issue, or "idle"), its weekly pace against the
  target and its seat ("Iris · okeanos@ seat").
- **Header:** the title and 1 hero verdict line beside it, 18 px on a soft chip of its state's surface (a warning icon
  and "Selene and Nyx offline · Iris needs a look", or "All 4 machines reachable" in green), then the totals: the
  state chips (working, idle, no data, offline) tinted, and the activity totals (runners online, jobs running, claude -p
  runs) quiet, with a small mark and muted words (a runner state that is not green keeps its ink). A faint wash of the card's state colour (slate when red) fades down the header.
- **Tile surface:** a soft 4-layer shadow, a vertical gradient (lighter at the top), a top highlight, a 4-DIP state rail
  on the left that fades out, and a faint state wash across the head; the machine glyph sits in a rounded badge.
- **Icons:** Segoe Fluent Icons (Segoe MDL2 Assets as fallback, a dot when neither exists): box for Docker, gears for CI
  runners and busy runners, command prompt for Running jobs, clock for the Claude limit, warning for the hero line,
  chevron on the footer button.
- **Groups inside a tile:** the meters, the Docker and CI panels, the limit and the running jobs each start 8 DIP below
  the row before (none on a tight card), twice the gap inside a group.
- **Tile, top to bottom:** name and state chip (the verdict first); OS, power, uptime and when it was seen; why it is idle; problems
  (yellow, red when offline); CPU, RAM and every disk as meters (label and value over a bar); Docker and CI runners as
  small panels; the Claude Code 5-hour limit with 70% and 90% marks; every running job with its
  ETA and passed checks, the claude -p run count on the Running jobs line.
- **Shrinking for short screens:** spacing tightens first, then the busy-runner names go, then tiles drop their meters,
  panels and limits one at a time, a closed tile its row of numbers (offline first, then idle; never the machine in focus),
  keeping their verdict, problems and jobs; only then are jobs cut per tile as "+N more" (machines out of focus first), and any room
  left is given back 1 job at a time. Lists are cut only after everything else.
- **Focus:** pointing at a pill cell outlines that machine's tile in the link colour and protects its jobs from cuts.
- The heartbeat has no GPU or temperature reading, so the card shows neither.

## Tokens

Colours are roles in `src/MachinesWidget.cs` (`Palette`); components never use raw hex outside it.

| Role | Dark | Light |
| --- | --- | --- |
| Card background | #2A2A40 → #18182A | #FFFFFF → #EEF1F8 |
| Tile (top → bottom) | #32324E → #2A2A42 | #FFFFFF → #F8FAFD |
| Text / sub text | #F8FAFC / #B4BAD0 | #111827 / #5B6478 |
| Working (mark / text) | #34D399 / #34D399 | #34D399 / #047857 |
| Idle, near a limit (mark / text) | #FBBF24 / #FBBF24 | #FBBF24 / #92400E |
| Offline, over a limit (mark / text) | #F87171 / #FF9494 | #F87171 / #B91C1C |
| Extended view: amber text; red mark / text | #FBBF24; #F87171 / #F87171 | #C2410C; #B91C1C / #B91C1C |
| Link, focus outline | #93C5FD | #1D4ED8 |
| CPU and battery / RAM / disk meters | #60A5FA / #2DD4BF / #818CF8 | #2563EB / #0D9488 / #4F46E5 |

- Text sits on state tints of at most 24 (dark) or 30 (light) alpha, limits panels at most 30 / 40, tile washes at most
  20 / 30, so every text colour is at least 4.5:1 on the card, both tile gradient ends and every tint in both themes
  (a self-test checks it; the lowest pair is about 4.53:1).
- Never pink, magenta, rose or purple-to-blue gradients: offline is #F87171 red, as in the CI Widget. **Red never fills
  a surface** (tinted red reads rose): offline tiles, problem bands, red limits panels (the card's and Show more
  details'), offline pill cells and the header use a slate surface (#64748B) and keep red on the rail, the mark, the
  bar and the text; red chips are outlined, not filled. Self-tests check the palette and every state tint against a
  pink/magenta hue band (285–352°), and scan the drawn pill, card and extended view for any pink-tinted surface
  (a pinkish block at least 13 x 13 px; rails, bars and text are thinner).
- Bars: 6 DIP, a one-hue gradient (lighter → full) on a track; limits bars carry 70% and 90% ticks and a ring at the
  current value.
- Type: Segoe UI; title 20 px and tile names 16 px semibold, every other text 14.7 px (11 pt), numbers in Segoe UI
  Bold (tabular figures; Semibold's are not); no card text below 11 pt (a self-test checks the sizes).
- Spacing: an 8-DIP grid: card padding 16 DIP, column and tile gaps 16 (8 tight), tile padding 8 (4 tight), tile text
  12 DIP in from its edges.
- Radius: card 12, tiles 12, limits panels 10, Docker/CI panels 8, chips and bars full.
- Motion: none; the card is drawn ahead, never on the hover path.

## Do and don't

- Do say what each number is ("4/4 up · 1 busy", "30 % of 931 GB"), with units.
- Do keep every running job visible when the screen has room; "+N more" is the last resort.
- Don't add keyboard shortcuts, modes or settings nobody asked for.
- Don't put real machine names, hosts or users in screenshots: renders use the invented sample data.

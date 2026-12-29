# Machines widget: sample pictures

A narrow Windows 11 taskbar pill that shows the state of your computers, and what each one is doing. The widget itself drew both pictures from fixed sample data: the 4 machines, the accounts and the jobs are made up.

## The pill

![The pill with 4 machines: Atlas with score 89, Iris with score 40, Selene and Nyx without a score](pill.png)

Each cell is 1 machine: its name, its score for today (a computer without one shows its CPU, memory and disk in %) and a bar in the color of its state. Green is working, yellow is idle, red is offline.

## Show more details

![4 machine cards with load, accounts, today's results and the day plan of each machine](details.png)

A click on the pill opens a card with the details of each machine. "Show more details" opens this view of the whole day.

## Run it yourself

```powershell
git clone https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget.git
cd hephaestus-machine-fleet-status-widget
powershell -NoProfile -ExecutionPolicy Bypass -File tests/run-tests.ps1 -Only render
```

This builds the widget, draws these views into `tests/out/render` and checks their sizes. It needs Windows and does not install the widget. The last line of a good run is:

```text
Section(s) render passed (not the full run)
```

[What is proven, and what is not](what-is-proven.md) · [Source and installation](https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget)

© 2026 Solarity AI LLC. All rights reserved.

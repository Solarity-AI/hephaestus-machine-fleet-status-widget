# What is proven

Each claim of the README and the [demo page](index.md), with its proof. The checks are in [`tests/run-tests.ps1`](https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/blob/main/tests/run-tests.ps1), in named sections. [GitHub Actions](https://github.com/Solarity-AI/hephaestus-machine-fleet-status-widget/actions/workflows/ci.yml) runs all of them on Windows for each pull request that changes code. They use made-up machines and contact none.

| Claim | Proof | State |
| --- | --- | --- |
| 1 command builds the widget and draws every view on a fresh clone | Section `render`: exit code 0, last line "Section(s) render passed (not the full run)" | proven |
| Green, yellow and red follow the rules of the README | Section `levels`: the machines in `tests/fixtures/levels.txt`, 1 result for each | proven |
| A job, a check or a fresh plan draft alone makes a machine green, and a source that was not read never does | Section `levels`: the cases from `fact-job` to `cooling-job` | proven |
| The card shows running jobs, problems, the footer and the menu as described | Section `ux`: "focused card rows, footer, menu and pill cells match ux.expected" | proven |
| A machine without a heartbeat shows its CPU, memory, disk and power from the ssh check, and a fresh heartbeat wins | Section `probe`: "the check reads CPU, memory, disk, power and uptime on Windows, Mac and Linux, and a fresh heartbeat wins" | proven |
| A tablet is read through a debug bridge, and each reason why it cannot be read has its own words | Section `probe`: "a tablet is read through a made-up debug bridge, and what was not read stays empty" | proven |
| A value that was not read says "no reading", never 0 | Section `ux`: "focused card rows, footer, menu and pill cells match ux.expected", its block "7 machines" | proven |
| 7 machines fit the pill and the card at 100 % and 150 %, with whole names | Section `ux`: the same block | proven |
| The pill fits the taskbar and the card fits the screen, at 100 % and 125 % | Section `render`: "fits the taskbar", "is exactly WxH px (the whole work area)" | proven |
| The compact pill is narrower than the full pill | Section `render`: "fits the taskbar and is narrower than the full pill" | proven |
| The pill finds its place beside other taskbar widgets | Section `strip`: "pill in the strip, taskbar fallback, card side and shell surfaces match strip.expected" | proven |
| A slow sign-in check does not make a machine offline | Section `probe`: "SSH replies survive a slow sign-in check" | proven |
| The last plan stays while a machine does not answer | Section `probe`: "the plan feed is read inside a probe, and the last one stays while its machine does not answer" | proven |
| An update that fails is put back | Section `install`: "a build without a passing self-test fails the gate", "a failed start puts the previous version back" | proven |
| The score token is encrypted on the disk | Section `ux`: "--save-score-token saves a piped token encrypted and refuses a bad one" | proven |
| The release ZIP holds the source and no program file | Section `package`: "zip holds no exe, pdb or tests" | proven |

## Not proven yet

| Claim | What is missing | State |
| --- | --- | --- |
| The widget shows the right state of real machines over ssh | A recorded run with real machines. The checks replay saved replies | not proven |
| The widget reads a real tablet, and a real Windows machine through an account without administrator rights | A recorded run with both. The checks use a made-up bridge, and the Windows reading runs on the test PC itself | not proven |
| A check changes nothing on the other machines | A comparison of a machine before and after a check. The README no longer says so | not proven |
| The Olympus token is never logged or written | A test that searches the log and the files for it. The README no longer says so | not proven |
| Reading the 5-hour limit costs no usage | A measured comparison of the limit before and after a reading. The README no longer says so | not proven |

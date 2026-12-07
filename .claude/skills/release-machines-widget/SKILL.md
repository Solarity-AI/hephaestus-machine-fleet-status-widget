---
name: release-machines-widget
description: Release a new version of the Machines widget (version bump, CHANGELOG heading, release zip, GitHub Release). Use when asked to release, publish or cut a version of this repo.
---

# Release the Machines widget

A release is 1 pull request that moves the version, then a GitHub Release with the zip that `tools/package.ps1` builds.
Agents never run `install.ps1` or `uninstall.ps1`.

1. Pick the version `<x.y.z>` (semver: a new feature moves the minor number, fixes only the patch number).
2. On a branch `feat/<issue>-release-<x.y.z>`, move the version in every place it is written (find them with
   `git grep -n '<old version>' -- . ':!CHANGELOG.md'`):
   - `public const string Version` in `src/MachinesWidget.cs` (`Program.Version`).
   - The example in `.github/ISSUE_TEMPLATE/bug.yml`.
   - Every `About (version …)` in `tests/fixtures/ux.expected` (LF line endings).
   - `CHANGELOG.md`: rename `## Unreleased` to `## <x.y.z> (<yyyy-mm-dd>)` and add a new empty `## Unreleased` above it.
3. Verify: `powershell -ExecutionPolicy Bypass -File tests/run-tests.ps1` must end `All tests passed` (its `package`
   section fails when the version and the newest CHANGELOG heading differ).
4. Ship the pull request the repo's way (`AGENTS.md`, Shipping) and squash merge it once CI is green.
5. On the merged `main`, build the release files:
   `powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1 -Version <x.y.z>`
   (it prints `Packaged version <x.y.z>` and writes `dist/machines-widget.zip`, `dist/SHA256SUMS.txt`,
   `dist/release-notes.md`).
6. Publish (an outward write: only when the owner asked for the release):
   `gh release create v<x.y.z> --latest --title "Machines widget <x.y.z>" --notes-file dist/release-notes.md dist/machines-widget.zip dist/SHA256SUMS.txt`
7. Check: `gh release view v<x.y.z> --json tagName,isLatest,assets` lists both files.

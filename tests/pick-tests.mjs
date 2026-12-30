// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// Prints the tests of tests/run-tests.ps1 that a change can reach, for its -Only: all, none or a list (ux,agents).
// Run:  node tests/pick-tests.mjs <base commit> [<head commit>]
// A path the table below does not know runs everything, and so does a base commit that is not there or cannot be read.
// Any other fault ends with an exit code and no list: CI turns red, never green.
import { spawnSync } from 'node:child_process';
import { basename } from 'node:path';

export const TESTS = ['plan', 'levels', 'probe', 'ux', 'strip', 'render', 'install/swap', 'install/updater', 'package', 'agents'];

// Which tests read a file. The first line that fits its path counts. No line fits workflows, lock files,
// tests/run-tests.ps1, this file or a new kind of file: they run everything.
const READERS = [
  [/^src\//, TESTS.filter((name) => name !== 'install/updater')],
  [/^tests\/fixtures\/plan-[^/]+\.(jsonl|expected)$/, ['plan']],
  [/^tests\/fixtures\/levels\.txt$/, ['levels']],
  [/^tests\/fixtures\/ux\.expected$/, ['ux']],
  [/^tests\/fixtures\/strip\.expected$/, ['strip']],
  [/^(un)?install\.ps1$/, ['install/swap', 'install/updater', 'package']],
  [/^tools\/install-swap\.ps1$/, ['install/swap', 'package']],
  [/^(tools\/release-update|widget-release-update)\.ps1$/, ['install/updater', 'package']],
  [/^tests\/widget-release-update-test\.ps1$/, ['install/updater']],
  [/^(tools\/(package\.ps1|privacy-check\.sh)|Install Machines Widget\.cmd|README\.md|CHANGELOG\.md|LICENSE)$/, ['package']],
  [/^(AGENTS\.md|\.claude\/settings\.json)$/, ['agents']],
  // Text no test reads. The package test also scans every file for private data: the privacy job runs that same scan.
  [/^([^/]+\.md|CITATION\.cff|(docs|\.claude\/skills|\.github\/(ISSUE_TEMPLATE|badges))\/.+)$/, []],
  [/^\.github\/(dependabot\.yml|pull_request_template\.md|release\.yml)$/, []],
];

export function pick(changes) {
  const picked = new Set(changes.length ? [] : TESTS);
  for (const { status, path } of changes) {
    const row = READERS.find(([pattern]) => pattern.test(path));
    for (const name of row ? row[1] : TESTS) picked.add(name);
    if (status === 'D') picked.add('agents'); // it checks that the files AGENTS.md names exist
  }
  return TESTS.filter((name) => picked.has(name));
}

const git = (...args) => spawnSync('git', args, { encoding: 'utf8', maxBuffer: 1 << 26 });
const readable = (commit) => git('rev-parse', '--verify', '--quiet', '--end-of-options', `${commit}^{tree}`).status === 0;

function changesBetween(base, head) {
  if (!base) throw new Error('name the base commit');
  if (!readable(head)) throw new Error(`cannot read the commit ${head}`);
  if (!readable(base)) return []; // nothing to compare with: everything runs
  const run = git('diff-tree', '-r', '-z', '--no-renames', '--name-status', base, head);
  if (run.status !== 0) throw new Error(`git diff-tree failed: ${run.stderr || run.error}`);
  return [...run.stdout.matchAll(/([A-Z])\0([^\0]+)\0/g)].map(([, status, path]) => ({ status, path }));
}

if (basename(process.argv[1] ?? '') === 'pick-tests.mjs') {
  try {
    const picks = pick(changesBetween(process.argv[2], process.argv[3] ?? 'HEAD'));
    const files = Number(picks.length > 0) + Number(picks.includes('install/updater')); // that part starts the 2nd test file
    console.error(`pick-tests: ${picks.length} of ${TESTS.length} tests, ${files} of 2 test files`);
    console.log(picks.length === TESTS.length ? 'all' : picks.join(',') || 'none');
  } catch (error) {
    console.error(`pick-tests: ${error.message}`);
    process.exitCode = 1;
  }
}

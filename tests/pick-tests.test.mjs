// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// Checks tests/pick-tests.mjs: which tests a change runs, what a fault does, and that its table still fits
// tests/run-tests.ps1. No network and no build; its small git repository stays in tests/out (ignored by git).
// Run:  node --test tests/pick-tests.test.mjs
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { TESTS, pick } from './pick-tests.mjs';

const root = dirname(dirname(fileURLToPath(import.meta.url)));
const changed = (...paths) => pick(paths.map((path) => ({ status: 'M', path })));
const deleted = (path) => pick([{ status: 'D', path }]);

test('a file that 1 test reads runs that test only', () => {
  assert.deepEqual(changed('tests/fixtures/strip.expected'), ['strip']);
  assert.deepEqual(changed('tests/fixtures/plan-todo.jsonl', 'tests/fixtures/plan-todo.expected'), ['plan']);
  assert.deepEqual(changed('tests/widget-release-update-test.ps1'), ['install/updater']);
  assert.deepEqual(changed('AGENTS.md'), ['agents']);
});

test('a file that a test reaches only through another program runs that test', () => {
  assert.deepEqual(changed('Install Machines Widget.cmd'), ['package']); // zipped by tools/package.ps1
  assert.ok(changed('src/WidgetStrip.cs').includes('strip')); // built into the widget that the test starts
  assert.deepEqual(changed('widget-release-update.ps1'), ['install/updater', 'package']);
});

test('the widget source runs every test but the release updater', () => {
  const want = TESTS.filter((name) => name !== 'install/updater');
  assert.deepEqual(changed('src/MachinesWidget.cs', 'CHANGELOG.md', 'README.md', 'docs/pill.png'), want);
});

test('a shared file, a lock file and an unknown file run everything', () => {
  for (const path of ['tests/run-tests.ps1', 'tests/pick-tests.mjs', 'tests/pick-tests.test.mjs', '.github/workflows/ci.yml',
    '.github/workflows/new.yml', '.github/actions/new/action.yml', '.gitattributes', 'package-lock.json', 'tests/fixtures/new.txt',
    'tests/fixtures/new.md', 'new.config']) {
    assert.deepEqual(changed('docs/index.md', path), TESTS, path);
    assert.deepEqual(deleted(path), TESTS, `${path} deleted`);
  }
  assert.deepEqual(pick([]), TESTS, 'no changed file at all is no answer');
});

test('text that no test reads runs none', () => {
  assert.deepEqual(changed('DESIGN.md', 'docs/index.md', 'docs/pill.png', '.github/ISSUE_TEMPLATE/bug.yml', 'CITATION.cff'), []);
});

test('a deleted file runs its tests and the check that the paths in AGENTS.md exist', () => {
  assert.deepEqual(deleted('tests/fixtures/plan-todo.jsonl'), ['plan', 'agents']);
  assert.deepEqual(deleted('docs/pill.png'), ['agents']);
});

// The program as the workflow runs it, on 3 commits of its own: ux.expected changed and a text deleted, then DESIGN.md.
const env = Object.fromEntries(Object.entries(process.env).filter(([name]) => !name.startsWith('GIT_')));
const repo = join(root, 'tests', 'out', 'pick-tests');
const git = (args, input) => {
  const run = spawnSync('git', args, { cwd: root, env, input, encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr);
  return run.stdout.trim();
};
const cli = (args, more = {}) => {
  const run = spawnSync(process.execPath, [join(root, 'tests', 'pick-tests.mjs'), ...args], { cwd: repo, env: { ...env, ...more }, encoding: 'utf8' });
  return { code: run.status, out: run.stdout.trim(), said: run.stderr };
};
const commit = (n, ...files) => `commit refs/heads/main\ncommitter t <t> 0 +0000\ndata 1\n${n}\n${files.join('\n')}\n`;
const put = (path, text) => `M 100644 inline ${path}\ndata ${text.length}\n${text}`;
git(['init', '-q', '-b', 'main', repo]);
git(['-C', repo, 'fast-import', '--force', '--quiet'], [
  commit(1, put('docs/old name.md', 'a'), put('tests/fixtures/ux.expected', 'a'), put('DESIGN.md', 'a')),
  commit(2, 'D docs/old name.md', put('tests/fixtures/ux.expected', 'b')),
  commit(3, put('DESIGN.md', 'b')),
].join('\n'));
const missing = '0123456789'.repeat(4);
const unreadable = git(['-C', repo, 'hash-object', '-t', 'commit', '-w', '--stdin'],
  `tree ${missing}\nauthor t <t> 0 +0000\ncommitter t <t> 0 +0000\n\nits files are gone\n`);

test('the program prints the tests between 2 commits, a deleted file included', () => {
  const run = cli(['HEAD~2', 'HEAD~1']);
  assert.deepEqual([run.code, run.out], [0, 'ux,agents']);
  assert.match(run.said, /2 of 10 tests/);
  assert.equal(cli(['HEAD~1']).out, 'none');
});

test('a base commit that is missing or cannot be read runs everything', () => {
  for (const base of [missing, 'HEAD~9', unreadable]) {
    const run = cli([base]);
    assert.deepEqual([run.code, run.out], [0, 'all'], base);
    assert.match(run.said, /10 of 10 tests/);
  }
});

test('a picker that fails ends with an exit code and prints no list', () => {
  for (const run of [cli(['HEAD~1', 'no-such-head']), cli(['HEAD~1', unreadable]), cli([]), cli(['HEAD~1'], { GIT_DIR: join(repo, 'gone') })]) {
    assert.notEqual(run.code, 0);
    assert.equal(run.out, '');
    assert.match(run.said, /^pick-tests: /m);
  }
});

// The table against the test program: what each section of tests/run-tests.ps1 names, comments left out.
const code = (path) => readFileSync(join(root, path), 'utf8').replace(/\r\n/g, '\n').replace(/<#[\s\S]*?#>/g, '').replace(/^\s*#.*$/gm, '');
const program = code('tests/run-tests.ps1');
const quoted = (text) => [...text.matchAll(/'([^']+)'/g)].map((m) => m[1]);
const list = (name) => quoted(program.match(new RegExp(`^\\$${name} = (.+)$`, 'm'))[1]);
const blocks = [...program.matchAll(/^if \((.*Test-Section .*)\) \{\n([\s\S]*?)^\}/gm)]
  .flatMap(([, when, text]) => quoted(when).map((section) => ({ section, text })));

test('the picker knows every section and part of tests/run-tests.ps1', () => {
  const parts = list('parts');
  const names = list('sections').flatMap((section) => {
    const own = parts.filter((part) => part.startsWith(`${section}/`));
    return own.length ? own : [section];
  });
  assert.deepEqual(TESTS, names);
  assert.deepEqual([...new Set(blocks.map((block) => block.section))].sort(), [...TESTS].sort());
});

test('a file that a section names is in the table for that section', () => {
  const files = git(['ls-files', '-z']).split('\0').filter(Boolean);
  const seen = new Set();
  for (const { section, text } of blocks) {
    const all = section === 'package' ? text + code('tools/package.ps1') : text;
    for (const file of files) {
      const names = [file, file.replace(/^tests\/(fixtures\/)?/, '')].flatMap((name) => [name, name.replaceAll('/', '\\')]);
      const used = names.some((name) => all.includes(`'${name}'`)) || (file.startsWith('src/') && /\$exe\b/.test(text));
      if (!used) continue;
      seen.add(`${section} ${file}`);
      assert.ok(changed(file).includes(section), `the ${section} test reads ${file}, but tests/pick-tests.mjs does not pick it`);
    }
  }
  assert.ok(seen.size >= 35, `only ${seen.size} files found in the sections`);
});

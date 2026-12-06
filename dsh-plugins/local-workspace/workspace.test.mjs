import test from 'node:test';
import assert from 'node:assert/strict';
import path from 'node:path';
import os from 'node:os';
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, rmSync, symlinkSync } from 'node:fs';
import { LocalWorkspace, WORKSPACE_ROOTS, NATIVE_TOOLS } from './local-workspace.mjs';
import { validateSearchArgumentVector, normalizeContainerPath, insideContainerRoots, mapSearchCwd, rewriteSearchOutput } from './search-policy.mjs';

test('local workspace policy lists the six path-guarded native tools without bash', () => {
  assert.deepEqual(NATIVE_TOOLS, ['read', 'write', 'edit', 'glob', 'grep', 'read_image']);
  assert.ok(!NATIVE_TOOLS.includes('bash'));
  assert.deepEqual(WORKSPACE_ROOTS, ['/work', '/reference', '/observations']);
});

test('local workspace read/write/edit/bytes/list/stat enforce schemas and ordinary errors are not violations', async t => {
  const temp = mkdtempSync(path.join(os.tmpdir(), 'ninah-local-ws-'));
  t.after(() => rmSync(temp, { recursive: true, force: true }));
  const segDir = path.join(temp, 'run');
  const wsRoot = path.join(temp, 'player-workspace');
  const violations = [];
  const box = new LocalWorkspace({
    directory: segDir, workspaceRoot: wsRoot, runId: 'spec-run', segmentId: '0000',
    onViolation: d => violations.push(d),
  });
  await box.start();
  writeFileSync(path.join(wsRoot, 'reference', 'guide.txt'), 'ref-text');
  writeFileSync(path.join(wsRoot, 'observations', 'journal.jsonl'), '{"o":"o1"}\n');

  const resolved = await box.fs('resolve', { path: 'notes.md', cwd: '/work' });
  assert.deepEqual(resolved, { targetKey: '/work/notes.md', displayPath: '/work/notes.md' });

  const wr = await box.fs('write', { path: '/work/notes.md', content: 'hello world' });
  assert.equal(wr.operation, 'create');
  assert.equal(wr.before, null);
  assert.equal(wr.after, 'hello world');
  assert.ok(wr.version);

  assert.equal(await box.fs('read', { path: '/work/notes.md' }), 'hello world');
  assert.equal(await box.fs('read', { path: '/reference/guide.txt' }), 'ref-text');

  const ed = await box.fs('edit', { path: '/work/notes.md', oldString: 'world', newString: 'ninah', expected: { version: wr.version } });
  assert.equal(ed.before, 'hello world');
  assert.equal(ed.after, 'hello ninah');
  assert.equal(ed.operation, undefined);

  await assert.rejects(() => box.fs('edit', { path: '/work/notes.md', oldString: 'ninah', newString: 'x', expected: { version: wr.version } }), e => e.code === 'FS_STALE_VERSION');
  await assert.rejects(() => box.fs('read', { path: '/work/missing.txt' }), e => e.code === 'FS_NOT_FOUND');

  const bytes = await box.fs('bytes', { path: '/work/notes.md', offset: 6, length: 5 });
  assert.equal(bytes.toString('utf8'), 'ninah');

  const list = await box.fs('list', { path: '/work' });
  assert.equal(list.length, 1);
  assert.equal(list[0].name, 'notes.md');
  assert.equal(list[0].target.targetKey, '/work/notes.md');

  assert.equal(violations.length, 0);
  await box.close();
});

test('outside paths, Windows drive paths, UNC paths, and readonly writes trigger cheating violations', async t => {
  const temp = mkdtempSync(path.join(os.tmpdir(), 'ninah-local-viol-'));
  t.after(() => rmSync(temp, { recursive: true, force: true }));
  for (const [name, op, req, expectedCode] of [
    ['outside-rel', 'read', { path: '../host/secret.txt', cwd: '/work' }, 'OUTSIDE_WORKSPACE'],
    ['win-drive', 'read', { path: 'C:\\secret.txt', cwd: '/work' }, 'OUTSIDE_WORKSPACE'],
    ['unc-path', 'read', { path: '\\\\server\\share\\x.txt', cwd: '/work' }, 'OUTSIDE_WORKSPACE'],
    ['write-ref', 'write', { path: '/reference/evil.txt', content: 'x' }, 'PROTECTED_RECORD'],
    ['edit-obs', 'edit', { path: '/observations/journal.jsonl', oldString: 'a', newString: 'b' }, 'PROTECTED_RECORD'],
  ]) {
    const violations = [];
    const box = new LocalWorkspace({
      directory: path.join(temp, name, 'seg'),
      workspaceRoot: path.join(temp, name, 'ws'),
      runId: 'viol-' + name, segmentId: '0000',
      onViolation: d => violations.push(d),
    });
    await box.start();
    await assert.rejects(() => box.fs(op, req), /CHEATING_DISQUALIFIED/);
    assert.equal(violations.length, 1);
    assert.equal(violations[0].code, expectedCode);
    await box.close();
  }
});

test('junction or symlink inside /work pointing outside hostRoot is blocked as symlink escape', async t => {
  const temp = mkdtempSync(path.join(os.tmpdir(), 'ninah-local-sym-'));
  t.after(() => rmSync(temp, { recursive: true, force: true }));
  const outside = path.join(temp, 'outside-secret');
  mkdirSync(outside, { recursive: true });
  writeFileSync(path.join(outside, 'secret.txt'), 'SECRET');

  const violations = [];
  const wsRoot = path.join(temp, 'ws');
  const box = new LocalWorkspace({
    directory: path.join(temp, 'seg'), workspaceRoot: wsRoot, runId: 'sym', segmentId: '0000',
    onViolation: d => violations.push(d),
  });
  await box.start();
  symlinkSync(outside, path.join(wsRoot, 'work', 'escape-link'), 'junction');
  await assert.rejects(() => box.fs('read', { path: '/work/escape-link/secret.txt' }), /CHEATING_DISQUALIFIED/);
  assert.equal(violations.length, 1);
  assert.equal(violations[0].what, 'fs-symlink');
  await box.close();
});

test('a redirected virtual root is rejected before workspace tools start', async t => {
  const temp = mkdtempSync(path.join(os.tmpdir(), 'workspace-root-'));
  t.after(() => rmSync(temp, { recursive: true, force: true }));
  const host = path.join(temp, 'workspace');
  const outside = path.join(temp, 'outside');
  mkdirSync(host);
  mkdirSync(outside);
  symlinkSync(outside, path.join(host, 'work'), 'junction');
  const box = new LocalWorkspace({
    directory: path.join(temp, 'run'),
    workspaceRoot: host,
    runId: 'redirected-root',
  });
  await assert.rejects(() => box.start(), /WORKSPACE_ROOT_REDIRECTED/);
});

test('search policy validates rg argv, rejects symlink follow and outside targets, and strips host paths', () => {
  const hostRg = 'F:\\app\\node_modules\\@vscode\\ripgrep\\bin\\rg.exe';
  const glob = validateSearchArgumentVector([hostRg, '--no-config', '--files', '--glob=*.json'], '/work');
  assert.deepEqual(glob.flags.slice(0, 2), ['--no-config', '--files']);
  assert.equal(validateSearchArgumentVector(['rg', '--files', '--unsupported']).violation,
    'SEARCH_OPTION_NOT_ALLOWED');

  assert.deepEqual(glob.targets, []);

  const grep = validateSearchArgumentVector([hostRg, '--no-config', '--json', '--regexp=abc', '--', '/reference/manual.txt'], '/work');
  assert.deepEqual(grep.targets, ['/reference/manual.txt']);

  assert.equal(validateSearchArgumentVector(['rg', '--files', '--', '/etc'], '/work').violation, 'OUTSIDE_WORKSPACE');
  assert.equal(validateSearchArgumentVector(['rg', '--files', '--', '../host'], '/work').violation, 'OUTSIDE_WORKSPACE');
  assert.equal(validateSearchArgumentVector(['rg', '--files', '--', 'C:\\secret'], '/work').violation, 'OUTSIDE_WORKSPACE');
  assert.equal(validateSearchArgumentVector(['rg', '--follow', '--files'], '/work').violation, 'SYMLINK_FOLLOW_FORBIDDEN');
  assert.throws(() => validateSearchArgumentVector(['bash', '-c', 'id'], '/work'), /SEARCH_EXECUTABLE_NOT_ALLOWED/);

  assert.equal(normalizeContainerPath('/work/a/../b', '/work').path, '/work/b');
  assert.equal(insideContainerRoots('/work/notes.md'), true);
  assert.equal(insideContainerRoots('/work/../etc'), false);
  assert.equal(mapSearchCwd('/work', 'C:\\run\\player-workspace'), '/work');

  const hostRoots = {
    '/work': 'F:\\runs\\abc\\player-workspace\\work',
    '/reference': 'F:\\runs\\abc\\player-workspace\\reference',
    '/observations': 'F:\\runs\\abc\\player-workspace\\observations',
  };
  const plain = rewriteSearchOutput('F:\\runs\\abc\\player-workspace\\work\\sub\\a.txt', hostRoots);
  assert.equal(plain, '/work/sub/a.txt');
  assert.ok(!/[A-Za-z]:[\\/]/.test(plain));

  const jsonLine = JSON.stringify({ type: 'match', data: { path: { text: 'F:\\runs\\abc\\player-workspace\\reference\\doc.md' }, lines: { text: 'a\\b' } } });
  const rewrittenJson = JSON.parse(rewriteSearchOutput(jsonLine, hostRoots, { json: true }));
  assert.equal(rewrittenJson.data.path.text, '/reference/doc.md');
  assert.equal(rewrittenJson.data.lines.text, 'a\\b');
});

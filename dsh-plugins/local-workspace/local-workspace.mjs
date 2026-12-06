import path from 'node:path';
import {
  appendFileSync, closeSync, existsSync, mkdirSync, openSync,
  readdirSync, readFileSync, readSync, realpathSync, renameSync,
  statSync, unlinkSync, writeFileSync,
} from 'node:fs';
import { randomUUID } from 'node:crypto';

export const WORKSPACE_ROOTS = Object.freeze(['/work', '/reference', '/observations']);
export const NATIVE_TOOLS = Object.freeze(['read', 'write', 'edit', 'glob', 'grep', 'read_image']);

export function isWindowsPath(value) {
  return /^[A-Za-z]:[\\/]/.test(value) || value.startsWith('\\\\') || value.includes('\\');
}

export function normalizeVirtualPath(value, cwd = '/work') {
  if (typeof value !== 'string' || value.length === 0) return { error: 'PATH_REQUIRED' };
  if (/^[A-Za-z]:[\\/]/.test(value) || value.startsWith('\\\\')) return { error: 'OUTSIDE_WORKSPACE' };
  if (value.includes('\\')) return { error: 'FS_PATH_SYNTAX' };
  const base = value.startsWith('/') ? value : `${cwd}/${value}`;
  const parts = [];
  for (const part of base.split('/')) {
    if (part === '' || part === '.') continue;
    if (part === '..') {
      if (parts.length === 0) return { error: 'OUTSIDE_WORKSPACE' };
      parts.pop();
      continue;
    }
    if (process.platform === 'win32' && /[<>:"|?*\x00-\x1f]|[. ]$|^(?:con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|$)/i.test(part)) {
      return { error: 'FS_PATH_SYNTAX' };
    }
    parts.push(part);
  }
  return { path: '/' + parts.join('/') };
}

export function insideWorkspaceRoots(virtualPath) {
  const normalized = normalizeVirtualPath(String(virtualPath), '/');
  if (normalized.error) return false;
  return WORKSPACE_ROOTS.some(root => normalized.path === root || normalized.path.startsWith(root + '/'));
}

function isSameOrInsideHostRoot(candidate, root) {
  const normCandidate = path.resolve(candidate);
  const normRoot = path.resolve(root);
  if (process.platform === 'win32') {
    const a = normCandidate.toLowerCase();
    const b = normRoot.toLowerCase();
    return a === b || a.startsWith(b.endsWith(path.sep) ? b : b + path.sep);
  }
  return normCandidate === normRoot || normCandidate.startsWith(normRoot.endsWith(path.sep) ? normRoot : normRoot + path.sep);
}

function statInfo(st) {
  return {
    type: st.isDirectory() ? 'directory' : 'file',
    size: st.size,
    version: `${st.dev}:${st.ino}:${st.size}:${Math.trunc(st.mtimeMs)}:${Math.trunc(st.ctimeMs)}`,
  };
}

/**
 * Pure-Node in-process path-guarded workspace enforcing the virtual POSIX layout
 * (/work writable, /reference and /observations read-only) without Docker, WSL, or shell access.
 */
export class LocalWorkspace {
  constructor({ directory, workspaceRoot, runId, segmentId = '0000', onViolation = () => {}, onFailure = () => {} }) {
    this.directory = path.resolve(directory);
    this.workspaceRoot = path.resolve(workspaceRoot);
    this.runId = runId;
    this.segmentId = segmentId;
    this.onViolation = onViolation;
    this.onFailure = onFailure;
    this.hostRoots = null;
    this.closed = false;
    this.disqualified = false;
    this.failed = false;
  }

  async start() {
    for (const sub of ['work', 'reference', 'observations']) {
      mkdirSync(path.join(this.workspaceRoot, sub), { recursive: true });
    }
    mkdirSync(this.directory, { recursive: true });

    try {
      const workspace = realpathSync(this.workspaceRoot);
      this.hostRoots = Object.fromEntries(WORKSPACE_ROOTS.map(root => {
        const expected = path.join(workspace, root.slice(1));
        const actual = realpathSync(expected);
        if (!isSameOrInsideHostRoot(actual, expected) || !isSameOrInsideHostRoot(expected, actual)) {
          throw new Error('WORKSPACE_ROOT_REDIRECTED:' + root);
        }
        return [root, actual];
      }));
    } catch (error) {
      throw this.fail({ kind: 'root-resolve-failed', detail: error.message }, 'SANDBOX_START_FAILED');
    }

    try {
      const probe = path.join(this.hostRoots['/work'], '.ninah-probe-' + randomUUID());
      writeFileSync(probe, '');
      unlinkSync(probe);
    } catch (error) {
      throw this.fail({ kind: 'workspace-not-writable', detail: error.message }, 'SANDBOX_WORKSPACE_NOT_WRITABLE');
    }

    const record = {
      schema: 'ninah-local-workspace-v1',
      mode: 'local',
      run_id: this.runId,
      segment_id: this.segmentId,
      allowed_roots: [...WORKSPACE_ROOTS],
      writable_roots: ['/work'],
      native_tools: [...NATIVE_TOOLS],
      shell: false,
      network: 'no_shell_no_network_tools',
      started_utc: new Date().toISOString(),
    };
    writeFileSync(path.join(this.directory, 'sandbox-workspace.json'), JSON.stringify(record, null, 2));
    writeFileSync(path.join(this.directory, 'sandbox-policy.json'), JSON.stringify({
      mode: 'local',
      allowed_roots: [...WORKSPACE_ROOTS],
      writable_roots: ['/work'],
      native_tools: [...NATIVE_TOOLS],
      shell: false,
      network: false,
    }, null, 2));
    return record;
  }

  resolveTarget(value, cwd = '/work', write = false) {
    if (!this.hostRoots) throw new Error('WORKSPACE_NOT_STARTED');
    if (this.closed || this.disqualified || this.failed) throw new Error('SANDBOX_CLOSED');
    if (typeof value !== 'string' || value.length === 0) {
      const err = new Error('PATH_REQUIRED');
      err.code = 'FS_IO_ERROR';
      throw err;
    }
    const normalized = normalizeVirtualPath(value, cwd);
    if (normalized.error === 'OUTSIDE_WORKSPACE') {
      throw this.recordViolation({ what: 'fs', code: 'OUTSIDE_WORKSPACE', path: value });
    }
    if (normalized.error === 'FS_PATH_SYNTAX') {
      const err = new Error('FS_PATH_SYNTAX');
      err.code = 'FS_IO_ERROR';
      throw err;
    }
    const virtualPath = normalized.path;
    const root = WORKSPACE_ROOTS.find(r => virtualPath === r || virtualPath.startsWith(r + '/'));
    if (!root) {
      throw this.recordViolation({ what: 'fs', code: 'OUTSIDE_WORKSPACE', path: value, resolved: virtualPath });
    }
    if (write && root !== '/work') {
      throw this.recordViolation({ what: 'fs', code: 'PROTECTED_RECORD', path: value, resolved: virtualPath });
    }
    const hostRoot = this.hostRoots[root];
    const rel = virtualPath === root ? '' : virtualPath.slice(root.length + 1);
    const hostPath = rel ? path.join(hostRoot, ...rel.split('/')) : hostRoot;

    // Walk up to the deepest existing ancestor and verify realpath stays inside hostRoot
    // so symlinks or directory junctions inside /work cannot escape to /observations or host paths.
    let probe = hostPath;
    while (!existsSync(probe)) {
      const parent = path.dirname(probe);
      if (parent === probe) break;
      probe = parent;
    }
    if (existsSync(probe)) {
      const realAncestor = realpathSync(probe);
      if (!isSameOrInsideHostRoot(realAncestor, hostRoot)) {
        throw this.recordViolation({
          what: 'fs-symlink',
          code: write ? 'PROTECTED_RECORD' : 'OUTSIDE_WORKSPACE',
          path: value,
          resolved: virtualPath,
        });
      }
    }

    return { virtualPath, hostPath, root };
  }

  statHost(hostPath) {
    if (!existsSync(hostPath)) return null;
    return statInfo(statSync(hostPath));
  }

  async fs(op, request = {}) {
    if (this.closed || this.disqualified || this.failed) throw new Error('SANDBOX_CLOSED');
    const write = op === 'write' || op === 'edit';
    const { virtualPath, hostPath, root } = this.resolveTarget(request.path, request.cwd ?? '/work', write);

    if (op === 'resolve') {
      return { targetKey: virtualPath, displayPath: virtualPath };
    }
    if (op === 'stat') {
      return this.statHost(hostPath);
    }
    if (op === 'read') {
      if (!existsSync(hostPath)) {
        const err = new Error(`cannot read "${virtualPath}": not found`);
        err.code = 'FS_NOT_FOUND';
        throw err;
      }
      const st = statSync(hostPath);
      if (!st.isFile()) {
        const err = new Error(`cannot read "${virtualPath}": not a regular file`);
        err.code = 'FS_NOT_REGULAR_FILE';
        throw err;
      }
      return readFileSync(hostPath, 'utf8');
    }
    if (op === 'bytes') {
      if (!existsSync(hostPath)) {
        const err = new Error(`cannot read "${virtualPath}": not found`);
        err.code = 'FS_NOT_FOUND';
        throw err;
      }
      const st = statSync(hostPath);
      if (!st.isFile()) {
        const err = new Error(`cannot read "${virtualPath}": not a regular file`);
        err.code = 'FS_NOT_REGULAR_FILE';
        throw err;
      }
      const offset = request.offset ?? 0;
      const length = request.length ?? 65536;
      const fd = openSync(hostPath, 'r');
      try {
        const toRead = Math.max(0, Math.min(length, st.size - offset));
        const buffer = Buffer.allocUnsafe(toRead);
        const bytesRead = toRead > 0 ? readSync(fd, buffer, 0, toRead, offset) : 0;
        return buffer.subarray(0, bytesRead);
      } finally {
        closeSync(fd);
      }
    }
    if (op === 'list') {
      if (!existsSync(hostPath)) {
        const err = new Error(`cannot list "${virtualPath}": not found`);
        err.code = 'FS_NOT_FOUND';
        throw err;
      }
      const st = statSync(hostPath);
      if (!st.isDirectory()) {
        const err = new Error(`cannot list "${virtualPath}": not a directory`);
        err.code = 'FS_NOT_DIRECTORY';
        throw err;
      }
      const names = readdirSync(hostPath).sort();
      const entries = [];
      for (const name of names) {
        const childHost = path.join(hostPath, name);
        try {
          const realChild = realpathSync(childHost);
          if (!isSameOrInsideHostRoot(realChild, this.hostRoots[root])) continue;
          const info = statInfo(statSync(realChild));
          const childVirtual = virtualPath === '/' ? '/' + name : `${virtualPath}/${name}`;
          entries.push({
            name,
            ...info,
            target: { targetKey: childVirtual, displayPath: childVirtual },
          });
        } catch {
          // Ignore dangling symlinks in directory listings.
        }
      }
      return entries;
    }
    if (op === 'write' || op === 'edit') {
      const exists = existsSync(hostPath);
      if (exists && statSync(hostPath).isDirectory()) {
        const err = new Error(`cannot ${op} "${virtualPath}": not a regular file`);
        err.code = 'FS_NOT_REGULAR_FILE';
        throw err;
      }
      const expected = request.expected;
      const info = this.statHost(hostPath);
      if (expected?.kind === 'createIfAbsent' && info) {
        const err = new Error(`cannot write "${virtualPath}": file already exists`);
        err.code = 'FS_NOT_OBSERVED';
        throw err;
      }
      if (expected?.version && (!info || info.version !== expected.version)) {
        const err = new Error(`cannot ${op} "${virtualPath}": stale version`);
        err.code = 'FS_STALE_VERSION';
        throw err;
      }
      const old = exists ? readFileSync(hostPath, 'utf8') : null;
      let content = request.content ?? '';
      if (op === 'edit') {
        if (old === null) {
          const err = new Error(`cannot edit "${virtualPath}": not found`);
          err.code = 'FS_NOT_FOUND';
          throw err;
        }
        const oldString = request.oldString;
        if (!oldString) {
          const err = new Error(`cannot edit "${virtualPath}": oldString not found`);
          err.code = 'FS_EDIT_NOT_FOUND';
          throw err;
        }
        const parts = old.split(oldString);
        const count = parts.length - 1;
        if (count === 0) {
          const err = new Error(`cannot edit "${virtualPath}": oldString not found`);
          err.code = 'FS_EDIT_NOT_FOUND';
          throw err;
        }
        if (count > 1 && !request.replaceAll) {
          const err = new Error(`cannot edit "${virtualPath}": oldString matched ${count} times`);
          err.code = 'FS_AMBIGUOUS_EDIT';
          throw err;
        }
        content = parts.join(request.newString ?? '');
      }
      mkdirSync(path.dirname(hostPath), { recursive: true });
      const temp = path.join(path.dirname(hostPath), `.ninah-tmp-${process.pid}-${randomUUID()}`);
      try {
        writeFileSync(temp, content, 'utf8');
        renameSync(temp, hostPath);
      } finally {
        if (existsSync(temp)) {
          try { unlinkSync(temp); } catch {}
        }
      }
      const outcome = {
        before: old,
        after: content,
        version: this.statHost(hostPath).version,
      };
      if (op === 'write') {
        outcome.operation = old === null ? 'create' : 'update';
      }
      return outcome;
    }

    const err = new Error(`UNKNOWN_FS_OP:${op}`);
    err.code = 'FS_IO_ERROR';
    throw err;
  }

  recordViolation(detail) {
    if (!this.disqualified) {
      this.disqualified = true;
      try {
        appendFileSync(path.join(this.directory, 'sandbox-violations.jsonl'), JSON.stringify({ utc: new Date().toISOString(), ...detail }) + '\n');
      } catch {}
      this.onViolation(detail);
    }
    const error = new Error('CHEATING_DISQUALIFIED');
    error.code = 'CHEATING_DISQUALIFIED';
    return error;
  }

  fail(detail, code) {
    if (!this.failed) {
      this.failed = true;
      try {
        appendFileSync(path.join(this.directory, 'sandbox-failures.jsonl'), JSON.stringify({ utc: new Date().toISOString(), code, ...detail }) + '\n');
      } catch {}
      this.onFailure?.(detail, code);
    }
    const error = new Error(code + (detail.detail ? ':' + detail.detail : ''));
    error.code = code;
    return error;
  }

  async close() {
    if (this.closed) return;
    this.closed = true;
    try {
      writeFileSync(path.join(this.directory, 'sandbox-teardown.json'), JSON.stringify({
        utc: new Date().toISOString(),
        mode: 'local',
        closed: true,
        removed: true,
      }, null, 2));
    } catch {}
  }
}

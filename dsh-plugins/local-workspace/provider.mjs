import path from 'node:path';
import { existsSync } from 'node:fs';
import { spawn } from 'node:child_process';
import { pathToFileURL } from 'node:url';
import { LocalWorkspace, insideWorkspaceRoots } from './local-workspace.mjs';
import { mapSearchCwd, validateSearchArgumentVector, rewriteSearchOutput } from './search-policy.mjs';

export const name = 'ninah-workspace-provider';

const VIRTUAL_WORKSPACE_ROOT = '/work';

function send(message) {
  process.stdout.write(JSON.stringify(message) + '\n');
}

function collectedStream(maxBytes) {
  const chunks = [];
  let bytes = 0;
  let total = 0;
  let dropped = false;
  return {
    push(chunk) {
      total += chunk.length;
      chunks.push(chunk);
      bytes += chunk.length;
      while (bytes > maxBytes) {
        const head = chunks[0];
        const excess = bytes - maxBytes;
        if (head.length <= excess) { chunks.shift(); bytes -= head.length; }
        else { chunks[0] = head.subarray(excess); bytes -= excess; }
        dropped = true;
      }
    },
    readFrom(fromByte) {
      const windowStart = total - bytes;
      const buffer = Buffer.concat(chunks);
      const lossy = fromByte < windowStart;
      return {
        text: (lossy ? buffer : buffer.subarray(fromByte - windowStart)).toString('utf8'),
        nextOffset: total,
        lossy,
      };
    },
  };
}

/**
 * Replace DSH's host filesystem and search subprocess providers with pure-Node path-guarded seams.
 * No ShellExecutor (bash) and no Docker/WSL container are used.
 */
export async function apply(ctx, config) {
  const unpackedRuntime = config.runtime.replace(/app\.asar([\\/])/i, 'app.asar.unpacked$1');
  const rgExecutable = config.rg_path ?? path.join(unpackedRuntime, 'node_modules/@vscode/ripgrep-win32-x64/bin/rg.exe');
  if (!path.isAbsolute(rgExecutable) || !existsSync(rgExecutable)) {
    throw new Error('Set rg_path to an absolute path to ripgrep');
  }
  const native = file => import(pathToFileURL(path.join(config.runtime, 'node_modules/@deepseek-ai', file)).href);
  const { FileSystem, FsError } = await native('dsh-fs/lib/index.js');
  const { SubprocessRuntime, SubprocessExecutableNotFoundError } = await native('dsh-subprocess/lib/index.js');

  let cheating = null;
  const reportViolation = detail => {
    if (cheating) return;
    cheating = detail;
    send({ type: 'sandbox-violation', detail });
    ctx.emit?.('ninah-sandbox/violation', detail);
  };
  const reportFailure = detail => {
    send({ type: 'sandbox-failure', detail });
    ctx.emit?.('ninah-sandbox/failure', detail);
  };

  const box = new LocalWorkspace({
    directory: config.directory,
    workspaceRoot: config.host_root,
    runId: config.run_id,
    segmentId: config.segment_id ?? '0000',
    onViolation: reportViolation,
    onFailure: reportFailure,
  });
  const record = await box.start();
  send({ type: 'sandbox-ready', workspace: record });
  ctx.effect(() => () => box.close());

  class LocalFileSystem extends FileSystem {
    async call(op, args) {
      try {
        return await box.fs(op, args);
      } catch (error) {
        throw new FsError(error.message, error.code ?? 'FS_IO_ERROR', { cause: error });
      }
    }
    resolve(p, options = {}) {
      return this.call('resolve', { path: p, cwd: options.cwd ?? VIRTUAL_WORKSPACE_ROOT });
    }
    processPath(target) {
      return target.targetKey;
    }
    fileUrl(target) {
      return 'file://' + target.targetKey;
    }
    contains(parent, child) {
      return child.targetKey === parent.targetKey || child.targetKey.startsWith(parent.targetKey.replace(/\/$/, '') + '/');
    }
    stat(target) {
      return this.call('stat', { path: target.targetKey }).then(value => value ?? undefined);
    }
    lstat(p, options) {
      return this.call('stat', { path: p, cwd: options?.cwd ?? VIRTUAL_WORKSPACE_ROOT }).then(value => value ?? undefined);
    }
    readText(target) {
      return this.call('read', { path: target.targetKey });
    }
    async *streamText(target) {
      let offset = 0;
      const decoder = new TextDecoder('utf-8', { fatal: true });
      for (;;) {
        const chunk = await this.call('bytes', { path: target.targetKey, offset, length: 65536 });
        if (!chunk.length) break;
        offset += chunk.length;
        yield decoder.decode(chunk, { stream: true });
      }
      const tail = decoder.decode();
      if (tail) yield tail;
    }
    async readBytes(target, _signal, maxBytes) {
      const bytes = await this.call('bytes', { path: target.targetKey, length: (maxBytes ?? 1024 * 1024) + 1 });
      if (maxBytes !== undefined && bytes.length > maxBytes) throw new FsError('file is too large to read', 'FS_TOO_LARGE');
      return bytes;
    }
    listDir(target) {
      return this.call('list', { path: target.targetKey });
    }
    writeText(target, content, expected) {
      return this.call('write', { path: target.targetKey, content, expected });
    }
    editText(target, edit, expected) {
      return this.call('edit', { path: target.targetKey, ...edit, expected });
    }
  }

  class LocalSearchSubprocess extends SubprocessRuntime {
    constructor(serviceCtx) {
      super(serviceCtx);
      this.live = new Set();
      serviceCtx.effect(() => () => {
        for (const child of this.live) { try { child.kill(); } catch {} }
      });
    }
    async resolveExecutable(command) {
      const base = String(command).replaceAll('\\', '/').split('/').at(-1).toLowerCase();
      if (base !== 'rg' && base !== 'rg.exe') {
        throw new SubprocessExecutableNotFoundError(`local search subprocess only provides rg, not ${command}`);
      }
      return rgExecutable;
    }
    spawn(spec) {
      if (box.closed || box.disqualified || box.failed) throw new Error('SANDBOX_CLOSED');
      if (spec.signal?.aborted) throw new Error('SEARCH_ABORTED');

      const mapped = mapSearchCwd(spec.cwd, box.workspaceRoot);
      if (typeof mapped !== 'string') throw box.recordViolation({ what: 'search-cwd', path: spec.cwd });
      if (!insideWorkspaceRoots(mapped)) throw box.recordViolation({ what: 'search-cwd', path: mapped });
      const resolvedCwd = box.resolveTarget(mapped, '/work', false);

      const verdict = validateSearchArgumentVector(spec.argv, resolvedCwd.virtualPath);
      if (verdict.violation) throw box.recordViolation({ what: 'search-argv', argv: spec.argv, violation: verdict.violation });

      const hostTargets = verdict.targets.map(target => box.resolveTarget(target, resolvedCwd.virtualPath, false).hostPath);
      const rgArgs = ['--no-config', '--no-ignore-parent', ...verdict.flags, ...(hostTargets.length ? ['--', ...hostTargets] : [])];
      const jsonMode = verdict.flags.includes('--json');

      const limit = disposition => typeof disposition === 'object' && Number.isFinite(disposition?.maxBytes) ? disposition.maxBytes : 0;
      const out = collectedStream(limit(spec.stdio?.stdout) || 1024 * 1024);
      const err = collectedStream(limit(spec.stdio?.stderr) || 64 * 1024);

      const child = spawn(rgExecutable, rgArgs, {
        cwd: resolvedCwd.hostPath,
        windowsHide: true,
        stdio: ['ignore', 'pipe', 'pipe'],
      });
      this.live.add(child);
      let outBuf = '', errBuf = '';
      child.stdout.on('data', chunk => { outBuf += chunk.toString('utf8'); });
      child.stderr.on('data', chunk => { errBuf += chunk.toString('utf8'); });
      const done = new Promise((resolve, reject) => {
        child.once('error', reject);
        child.once('close', (code, signal) => {
          this.live.delete(child);
          if (outBuf) out.push(Buffer.from(rewriteSearchOutput(outBuf, box.hostRoots, { json: jsonMode }), 'utf8'));
          if (errBuf) err.push(Buffer.from(rewriteSearchOutput(errBuf, box.hostRoots, { json: false }), 'utf8'));
          resolve({ exitCode: code, signal: signal ?? null });
        });
        spec.signal?.addEventListener('abort', () => { try { child.kill(); } catch {} }, { once: true });
      });
      return {
        done,
        collected: { stdout: out, stderr: err },
        terminate: () => { try { child.kill(); } catch {} return done.then(() => undefined); },
        waitForExit: () => done.then(() => undefined),
      };
    }
    spawnTerminal() {
      throw new Error('LOCAL_TERMINAL_UNSUPPORTED');
    }
  }

  new LocalFileSystem(ctx);
  new LocalSearchSubprocess(ctx);
  ctx.provide('ninahSandbox');
  ctx.set('ninahSandbox', {
    workspace: record,
    close: () => box.close(),
  });
}

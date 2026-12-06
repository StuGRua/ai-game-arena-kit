import { WORKSPACE_ROOTS, isWindowsPath, normalizeVirtualPath, insideWorkspaceRoots } from './local-workspace.mjs';

export { WORKSPACE_ROOTS, isWindowsPath, normalizeVirtualPath, insideWorkspaceRoots };
export const RG_BINARIES = new Set(['rg', 'rg.exe']);

const searchSwitches = new Set([
  '--no-config', '--files', '--json', '--hidden', '--no-ignore',
  '--no-ignore-vcs', '--no-ignore-dot', '--no-ignore-global', '--no-ignore-parent',
  '--color=never', '--no-heading', '--with-filename', '--line-number', '--column',
  '--fixed-strings', '--ignore-case', '--smart-case', '--case-sensitive',
  '--multiline', '--multiline-dotall', '--sort=path',
]);

const searchArgument = /^--(?:glob|iglob|regexp|max-count|max-depth|max-columns|context|before-context|after-context)=/;

export function normalizeContainerPath(value, cwd = '/work') {
  return normalizeVirtualPath(value, cwd);
}

export function insideContainerRoots(targetPath) {
  return insideWorkspaceRoots(targetPath);
}

/**
 * Validate the ripgrep argv produced by @deepseek-ai/dsh-tool-fs-search.
 * Only rg / rg.exe are accepted. The option allowlist excludes host file and process inputs;
 * symlink-following flags (-L/--follow)
 * and targets resolving outside /work, /reference, or /observations are rejected as violations.
 */
export function validateSearchArgumentVector(argv, cwd = '/work') {
  if (!Array.isArray(argv) || argv.length === 0) throw new Error('SEARCH_ARGV_REQUIRED');
  const binary = String(argv[0]).replaceAll('\\', '/').split('/').at(-1).toLowerCase();
  if (!RG_BINARIES.has(binary)) {
    throw new Error('SEARCH_EXECUTABLE_NOT_ALLOWED:' + binary);
  }
  const rest = argv.slice(1);
  const marker = rest.indexOf('--');
  const flags = marker >= 0 ? rest.slice(0, marker) : rest;
  const targets = marker >= 0 ? rest.slice(marker + 1) : [];

  for (const flag of flags) {
    if (flag === '-L' || flag === '--follow') {
      return { violation: 'SYMLINK_FOLLOW_FORBIDDEN', flags, targets };
    }
    if (typeof flag !== 'string' || (!searchSwitches.has(flag) && !searchArgument.test(flag))) {
      return { violation: 'SEARCH_OPTION_NOT_ALLOWED', flags, targets };
    }
  }

  const resolved = [];
  for (const target of targets) {
    const normalized = normalizeVirtualPath(target, cwd);
    if (normalized.error) return { violation: normalized.error, flags, targets };
    if (!insideWorkspaceRoots(normalized.path)) return { violation: 'OUTSIDE_WORKSPACE', flags, targets };
    resolved.push(normalized.path);
  }
  return { flags, targets: resolved };
}

export function mapSearchCwd(cwd, workspaceRoot) {
  const value = String(cwd ?? '/work').replaceAll('\\', '/');
  const root = String(workspaceRoot).replaceAll('\\', '/');
  for (const [host, virtual] of [
    [`${root}/work`, '/work'],
    [`${root}/reference`, '/reference'],
    [`${root}/observations`, '/observations'],
  ]) {
    if (value === host || value.startsWith(host + '/')) return virtual + value.slice(host.length);
  }
  if (value.startsWith('/')) return value;
  return normalizeVirtualPath(value, '/work');
}

function escapeRegExp(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

/**
 * Strip all host root path spellings (Windows backslash, forward-slash, JSON-escaped)
 * from ripgrep stdout/stderr and normalize path separators inside virtual paths so no
 * host drive paths leak into model context.
 */
export function rewriteSearchOutput(text, hostRoots, { json = false } = {}) {
  if (!text || !hostRoots) return text;
  let out = text;
  for (const [virtualRoot, hostRoot] of Object.entries(hostRoots)) {
    const native = hostRoot.replace(/[/\\]+$/, '');
    const forward = native.replaceAll('\\', '/');
    const escaped = native.replaceAll('\\', '\\\\');
    const variants = [...new Set([escaped, native, forward])].sort((a, b) => b.length - a.length);
    for (const variant of variants) {
      if (!variant) continue;
      const flags = process.platform === 'win32' ? 'gi' : 'g';
      out = out.replace(new RegExp(escapeRegExp(variant), flags), virtualRoot);
    }
  }
  if (json) {
    return out.split('\n').map(line => {
      if (!line.trim()) return line;
      try {
        const obj = JSON.parse(line);
        if (obj?.data?.path?.text) {
          obj.data.path.text = obj.data.path.text.replaceAll('\\', '/');
          return JSON.stringify(obj);
        }
      } catch {}
      return line;
    }).join('\n');
  }
  return out.replaceAll('\\', '/');
}

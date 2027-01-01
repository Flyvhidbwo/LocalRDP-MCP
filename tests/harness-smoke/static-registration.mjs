import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { readFileSync } from 'node:fs';
import { Socket } from 'node:net';
import { setTimeout as wait } from 'node:timers/promises';

assert.ok(process.env.DSH_HOME, 'A dedicated DSH_HOME is required');
const version = process.env.HARNESS_SMOKE_VERSION;
assert.ok(['0.4.0-alpha.2', '0.4.0-rc.1', '0.4.0-rc.2', '0.4.1-alpha.1', '0.4.1-alpha.2'].includes(version), 'Expected an exact Harness fixture version');
const req = createRequire(join(process.cwd(), 'package.json'));
const cli = dirname(req.resolve('@deepseek-ai/dsh/package.json'));
const readJson = path => JSON.parse(readFileSync(path, 'utf8'));
assert.equal(readJson(join(cli, 'package.json')).version, version);
const mcp = readJson(req.resolve('@deepseek-ai/dsh-mcp-client/package.json'));
assert.equal(mcp.version, version);
assert.equal(mcp.dependencies['@modelcontextprotocol/client'], '2.2.0');
assert.equal(mcp.dependencies['@modelcontextprotocol/core'], '2.2.0');

// Do not permit the host process to contact providers, telemetry, or other external services.
const connect = Socket.prototype.connect;
Socket.prototype.connect = function (...args) {
  const arg = Array.isArray(args[0]) ? args[0][0] : args[0];
  const host = typeof arg === 'object' ? arg.host : typeof args[1] === 'string' ? args[1] : undefined;
  if (host && !['localhost', '127.0.0.1', '::1'].includes(host)) throw new Error('Non-loopback TCP is disabled in this smoke test');
  return Reflect.apply(connect, this, args);
};

const { runProfile } = await import(pathToFileURL(join(cli, 'lib', 'profile-boot.js')));
const { loadLayeredEnv } = await import(pathToFileURL(req.resolve('@deepseek-ai/dsh-app-boot')));
// The Web launcher prints a temporary login URL; omit it from CI logs.
const log = console.log;
console.log = (...args) => log(...(typeof args[0] === 'string' && args[0].startsWith('dsh web: http')
  ? ['dsh web: listening on loopback']
  : args));
const { ctx, shutdown } = await runProfile({
  environment: loadLayeredEnv('dsh'),
  profile: 'web',
  patchFiles: [],
  args: ['--host', '127.0.0.1', '--port', '0', '--no-open'],
});
const names = () => ctx.tools.getAll().map(tool => tool.name).filter(name => name.startsWith('mcp__localrdp__'));
let discovered;
try {
  const deadline = Date.now() + 15000;
  do {
    discovered = names();
    if (discovered.length === 18) break;
    await wait(200);
  } while (Date.now() < deadline);
  assert.equal(discovered.length, 18, 'Caller-visible static LocalRDP tools');
  assert.equal(new Set(discovered).size, 18, 'Duplicate public names');
  for (const raw of ['desktop_status', 'desktop_acquire', 'desktop_release']) {
    assert.ok(discovered.includes('mcp__localrdp__' + raw), 'Missing tool ' + raw);
  }
  assert.equal(ctx.mcpManager.list().some(server => server.name === 'localrdp'), false, 'Static registration must not appear as manager-owned');
} finally {
  await ctx.fiber.dispose();
  await shutdown.shutdown(0);
}
console.log(`Harness ${version}: 18 caller-visible LocalRDP tools; no managed entry; clean Web teardown. No tools invoked.`);

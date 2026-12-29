import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { Client } from '@modelcontextprotocol/client';
import { StdioClientTransport } from '@modelcontextprotocol/client/stdio';

const command = fileURLToPath(new URL('../../bin/LocalRdpMcp.exe', import.meta.url));
const client = new Client({ name: 'localrdp-ci', version: '0.0.1' }, {
  versionNegotiation: { mode: 'auto' },
});
const transport = new StdioClientTransport({ command, args: ['--stdio'] });
const options = { timeout: 10_000 };

let version;
let count;
try {
  // Match Harness rc.4's SDK and negotiation mode. Auto mode tries its
  // disposable discover probe, then performs a live legacy handshake.
  await client.connect(transport, options);
  version = client.getNegotiatedProtocolVersion();
  assert.equal(version, '2025-11-25');
  assert.equal(client.getServerVersion()?.name, 'localrdp');
  assert.ok(transport.pid > 0, 'Expected a live stdio session process');

  await client.ping(options);
  const { tools } = await client.listTools(undefined, options);
  count = tools.length;
  const schemas = new Map(tools.map(tool => [tool.name, tool.inputSchema]));
  for (const name of ['desktop_status', 'desktop_acquire', 'desktop_release']) {
    const schema = schemas.get(name);
    assert.equal(schema?.type, 'object', name);
    assert.equal(schema.additionalProperties, false, name);
    assert.deepEqual(schema.required ?? [], [], name);
  }
  const lease = schemas.get('desktop_acquire').properties;
  assert.equal(lease?.ttlSeconds?.type, 'integer');
  assert.equal(lease?.waitMs?.type, 'integer');
} finally {
  await client.close();
}

console.log(`MCP SDK 2.2.0 auto: negotiated ${version}, ping passed, discovered ${count} tools, closed. No tools invoked.`);

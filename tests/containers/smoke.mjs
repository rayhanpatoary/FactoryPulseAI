import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { promisify } from 'node:util';

const require = createRequire(new URL('../../src/FactoryPulse.Web/package.json', import.meta.url));
const { HubConnectionBuilder, HttpTransportType, LogLevel } = require('@microsoft/signalr');
const project = process.argv[2];
const origin = `https://localhost:${process.env.FACTORYPULSE_WEB_PORT}`;
const password = readFileSync(0, 'utf8').trim();
const cookies = new Map();

async function request(path, status, options = {}) {
  const { headers, ...init } = options;
  const response = await fetch(origin + path, {
    redirect: 'manual',
    signal: AbortSignal.timeout(8000),
    ...init,
    headers: { Cookie: cookieHeader(), ...headers },
  });
  assert.equal(response.status, status, path);
  for (const header of response.headers.getSetCookie()) {
    const [pair] = header.split(';', 1);
    const separator = pair.indexOf('=');
    cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
  }
  return response;
}

function cookieHeader() {
  return Array.from(cookies, ([name, value]) => `${name}=${value}`).join('; ');
}

async function csrf() {
  await request('/api/auth/csrf', 204);
  return decodeURIComponent(cookies.get('XSRF-TOKEN'));
}

const html = await request('/machines/demo', 200);
assert.equal(html.headers.get('cache-control'), 'no-cache');
const script = (await html.text()).match(/src="(main-[A-Z0-9]{8}\.js)"/)[1];
const asset = await request('/' + script, 200);
assert.match(asset.headers.get('cache-control'), /immutable/);
assert.equal(asset.headers.get('content-encoding'), 'gzip');
await asset.arrayBuffer();
await request('/api/machines', 401);
await request('/hubs/monitoring/negotiate', 401, { method: 'POST' });

const login = {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify({ userName: 'smoke-user', password }),
};
await request('/api/auth/login', 400, login);
login.headers['X-XSRF-TOKEN'] = await csrf();
const signedIn = await request('/api/auth/login', 200, login);
const sessionCookie = signedIn.headers.getSetCookie().find((header) => header.startsWith('__Host-FactoryPulse='));
for (const attribute of [/; secure/i, /; httponly/i, /; samesite=strict/i]) {
  assert.match(sessionCookie, attribute);
}
const session = await signedIn.json();
assert.deepEqual(session.roles, ['Viewer']);
assert.ok(Math.abs(Date.parse(session.expiresAtUtc) - Date.now() - 420_000) < 15_000);
await request('/api/alarms/1/acknowledge', 403, {
  method: 'POST', headers: { 'X-XSRF-TOKEN': await csrf() },
});
const machines = await (await request('/api/machines', 200)).json();
assert.ok(machines.length > 0);
await request('/hubs/monitoring/negotiate', 403, {
  method: 'POST', headers: { Origin: 'https://unrelated.invalid' },
});

const hub = new HubConnectionBuilder()
  .withUrl(origin + '/hubs/monitoring', {
    transport: HttpTransportType.WebSockets,
    headers: { Origin: origin, Cookie: cookieHeader() },
  })
  .configureLogging(LogLevel.None)
  .withAutomaticReconnect()
  .build();

async function readLiveTelemetry(start) {
  let timer;
  let handler;
  const event = new Promise((resolve, reject) => {
    handler = resolve;
    hub.on('MachineReadingUpdated', handler);
    timer = setTimeout(() => reject(new Error('Timed out waiting for a live machine reading')), 25_000);
  });
  try {
    const [, reading] = await Promise.all([start(), event]);
    return reading;
  } finally {
    clearTimeout(timer);
    hub.off('MachineReadingUpdated', handler);
  }
}

try {
  await readLiveTelemetry(() => hub.start());
  const history = `/api/machines/${machines[0].id}/readings`;
  let stored;
  for (let attempt = 0; attempt < 10 && !stored; attempt++) {
    const page = await (await request(history, 200)).json();
    [stored] = page.items;
    if (!stored) await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  assert.ok(stored, 'The simulator persisted a reading');
  const savedHistory = history + '?toUtc=' + encodeURIComponent(new Date().toISOString());
  let reconnectTimer;
  const reconnected = new Promise((resolve, reject) => {
    hub.onreconnected(resolve);
    reconnectTimer = setTimeout(() => reject(new Error('SignalR did not reconnect after API recreation')), 60_000);
  });
  try {
    await Promise.all([
      reconnected,
      promisify(execFile)('docker', ['compose', '-f', 'compose.yaml', '--env-file', '.env.example',
        '-p', project, 'up', '-d', '--wait',
        '--wait-timeout', '90', '--no-build', '--force-recreate', 'api']),
    ]);
  } finally {
    clearTimeout(reconnectTimer);
  }
  await readLiveTelemetry(async () => {});
  assert.equal((await (await request('/api/auth/me', 200)).json()).userName, 'smoke-user');
  assert.deepEqual((await (await request('/api/machines', 200)).json()).map(({ id }) => id),
    machines.map(({ id }) => id));
  const saved = await (await request(savedHistory, 200)).json();
  assert.ok(saved.items.some((reading) => JSON.stringify(reading) === JSON.stringify(stored)),
    'A reading persisted before recreation is still readable');
  await request('/api/auth/logout', 204, { method: 'POST', headers: { 'X-XSRF-TOKEN': await csrf() } });
  await request('/api/auth/me', 401);
} finally {
  await hub.stop();
}
console.log('HTTPS, Angular, REST, CSRF, roles, WebSockets, and persisted Identity and key ring verified.');

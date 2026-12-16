// Loopback HTTP/CONNECT link shaper and fault injector for FMSWIN-0724 / FMSWIN-0745 (F13-04, F13-08).
// Uses only Node.js built-ins. Listens on 127.0.0.1 only.

import http from 'node:http';
import https from 'node:https';
import net from 'node:net';
import tls from 'node:tls';
import { appendFile, mkdir, readFile, writeFile } from 'node:fs/promises';
import { dirname } from 'node:path';
import assert from 'node:assert/strict';

function parseArgs(argv) {
  const cmd = argv[0] || '';
  const opts = {};
  for (let i = 1; i < argv.length; i += 1) {
    const token = argv[i];
    if (!token.startsWith('--')) throw new Error(`unexpected argument: ${token}`);
    const key = token.slice(2);
    const next = argv[i + 1];
    if (next === undefined || next.startsWith('--')) {
      opts[key] = true;
    } else {
      opts[key] = next;
      i += 1;
    }
  }
  return { cmd, opts };
}

function defaultFaultState() {
  return {
    mode: 'pass',
    hostFilter: '',
    pathPrefix: '',
    durationSec: 0,
    expiresAtMs: 0,
    everyN: 0,
    delayMs: 0,
    bandwidthBytesPerSec: 0,
    dropAfterBytes: 0,
    matchCounter: 0,
  };
}

function createShaperServer(config = {}) {
  const proxyPort = Number(config.proxyPort ?? 24480);
  const controlPort = Number(config.controlPort ?? 24481);
  const dataDir = config.dataDir ? String(config.dataDir) : '';
  const readyFile = config.readyFile ? String(config.readyFile) : '';
  const mitmHost = config.mitmHost ? String(config.mitmHost).toLowerCase() : '';
  const caCertPem = config.caCertPem || '';
  const caKeyPem = config.caKeyPem || '';
  const hasMitm = Boolean(mitmHost && caCertPem && caKeyPem);

  let fault = defaultFaultState();
  let totalRequests = 0;
  let totalTunnels = 0;
  let totalBytesIn = 0;
  let totalBytesOut = 0;
  const perHost = {};
  const events = [];
  const MAX_EVENTS = 500;
  const activeSockets = new Set();

  function recordEvent(ev) {
    const entry = {
      seq: events.length + 1,
      atMs: Date.now(),
      atIso: new Date().toISOString(),
      ...ev,
    };
    if (events.length >= MAX_EVENTS) events.shift();
    events.push(entry);
    if (dataDir) {
      appendFile(`${dataDir}/events.jsonl`, `${JSON.stringify(entry)}\n`, 'utf8').catch(() => {});
    }
  }

  function bumpHost(host, bytesIn, bytesOut) {
    const key = (host || 'unknown').toLowerCase();
    if (!perHost[key]) perHost[key] = { requests: 0, tunnels: 0, bytesIn: 0, bytesOut: 0 };
    perHost[key].bytesIn += bytesIn;
    perHost[key].bytesOut += bytesOut;
    totalBytesIn += bytesIn;
    totalBytesOut += bytesOut;
    return perHost[key];
  }

  function activeMode() {
    if (fault.expiresAtMs > 0 && Date.now() >= fault.expiresAtMs) {
      fault = defaultFaultState();
    }
    return fault;
  }

  function matchesTarget(host, pathname) {
    const f = activeMode();
    const h = (host || '').toLowerCase();
    const p = pathname || '/';
    if (f.hostFilter && !h.includes(f.hostFilter.toLowerCase())) return false;
    if (f.pathPrefix && !p.startsWith(f.pathPrefix)) return false;
    return true;
  }

  async function maybeDelay(ms) {
    if (ms > 0) await new Promise((r) => setTimeout(r, ms));
  }

  function writeThrottled(dest, buf, bps, dropAfter) {
    if ((!bps || bps <= 0) && (!dropAfter || dropAfter <= 0)) {
      if (buf.length > 0) dest.write(buf);
      return Promise.resolve(false);
    }
    return new Promise((resolve) => {
      let offset = 0;
      const chunkBytes = bps > 0 ? Math.max(256, Math.floor(bps / 20)) : buf.length;
      const tickMs = bps > 0 ? Math.max(10, Math.round((chunkBytes / bps) * 1000)) : 0;
      const step = () => {
        if (dest.destroyed) {
          resolve(true);
          return;
        }
        if (dropAfter > 0 && offset >= dropAfter) {
          dest.destroy();
          resolve(true);
          return;
        }
        const remaining = buf.length - offset;
        if (remaining <= 0) {
          resolve(false);
          return;
        }
        let take = Math.min(remaining, chunkBytes);
        if (dropAfter > 0 && offset + take > dropAfter) {
          take = Math.max(0, dropAfter - offset);
        }
        if (take > 0) {
          dest.write(buf.subarray(offset, offset + take));
          offset += take;
        }
        if (dropAfter > 0 && offset >= dropAfter) {
          dest.destroy();
          resolve(true);
          return;
        }
        if (offset >= buf.length) {
          resolve(false);
          return;
        }
        setTimeout(step, tickMs);
      };
      step();
    });
  }

  function buildDriveErrorJson(statusCode, reason, message) {
    return JSON.stringify({
      error: {
        code: statusCode,
        message,
        errors: [{ domain: 'usageLimits', reason, message }],
      },
    });
  }

  async function handleHttpTarget(req, res, targetUrl) {
    const startMs = Date.now();
    const host = targetUrl.host;
    const pathname = targetUrl.pathname;
    const f = activeMode();
    const matched = matchesTarget(host, pathname);

    const reqChunks = [];
    for await (const c of req) reqChunks.push(c);
    const reqBody = Buffer.concat(reqChunks);

    totalRequests += 1;
    const hStat = bumpHost(host, reqBody.length, 0);
    hStat.requests += 1;

    if (matched) {
      f.matchCounter += 1;
      await maybeDelay(f.delayMs);

      if (f.mode === 'blackhole') {
        recordEvent({ kind: 'http', method: req.method, host, path: pathname, fault: 'blackhole', status: 0 });
        req.socket.destroy();
        return;
      }
      if (f.mode === 'daily-limit') {
        const body = buildDriveErrorJson(403, 'dailyLimitExceeded', 'User Rate Limit / Daily Limit Exceeded (lab shaper)');
        bumpHost(host, 0, Buffer.byteLength(body));
        recordEvent({ kind: 'http', method: req.method, host, path: pathname, fault: 'daily-limit', status: 403 });
        res.writeHead(403, { 'Content-Type': 'application/json' });
        res.end(body);
        return;
      }
      if (f.mode === 'rate-limit') {
        const body = buildDriveErrorJson(429, 'rateLimitExceeded', 'Rate Limit Exceeded (lab shaper)');
        bumpHost(host, 0, Buffer.byteLength(body));
        recordEvent({ kind: 'http', method: req.method, host, path: pathname, fault: 'rate-limit', status: 429 });
        res.writeHead(429, { 'Content-Type': 'application/json', 'Retry-After': '1' });
        res.end(body);
        return;
      }
      if (f.mode === 'server-error' && (f.everyN <= 1 || (f.matchCounter % f.everyN) === 0)) {
        const body = buildDriveErrorJson(503, 'backendError', 'Backend Error (lab shaper)');
        bumpHost(host, 0, Buffer.byteLength(body));
        recordEvent({ kind: 'http', method: req.method, host, path: pathname, fault: 'server-error', status: 503 });
        res.writeHead(503, { 'Content-Type': 'application/json' });
        res.end(body);
        return;
      }
    }

    const clientMod = targetUrl.protocol === 'https:' ? https : http;
    const fwdHeaders = { ...req.headers };
    delete fwdHeaders['proxy-connection'];
    delete fwdHeaders['proxy-authorization'];
    fwdHeaders.host = targetUrl.host;

    const upReq = clientMod.request(targetUrl, { method: req.method, headers: fwdHeaders }, async (upRes) => {
      const chunks = [];
      for await (const c of upRes) chunks.push(c);
      let respBuf = Buffer.concat(chunks);
      let injected = 'none';
      if (matched && f.mode === 'corrupt-byte' && respBuf.length > 0) {
        respBuf = Buffer.from(respBuf);
        respBuf[0] ^= 0xff;
        injected = 'corrupt-byte';
      }
      const outHeaders = { ...upRes.headers };
      delete outHeaders['transfer-encoding'];
      outHeaders['content-length'] = String(respBuf.length);
      bumpHost(host, 0, respBuf.length);
      recordEvent({
        kind: 'http',
        method: req.method,
        host,
        path: pathname,
        fault: injected,
        status: upRes.statusCode || 200,
        bytesIn: reqBody.length,
        bytesOut: respBuf.length,
        ms: Date.now() - startMs,
      });
      res.writeHead(upRes.statusCode || 200, outHeaders);
      const dropped = await writeThrottled(res, respBuf, matched ? f.bandwidthBytesPerSec : 0, matched ? f.dropAfterBytes : 0);
      if (!dropped && !res.writableEnded) res.end();
    });

    upReq.on('error', (err) => {
      recordEvent({ kind: 'http-error', method: req.method, host, path: pathname, error: err.message });
      if (!res.headersSent) {
        res.writeHead(502, { 'Content-Type': 'text/plain' });
        res.end(`shaper upstream error: ${err.message}`);
      }
    });
    if (reqBody.length > 0) upReq.write(reqBody);
    upReq.end();
  }

  const proxyServer = http.createServer((req, res) => {
    try {
      const targetUrl = new URL(req.url);
      handleHttpTarget(req, res, targetUrl);
    } catch {
      res.writeHead(400, { 'Content-Type': 'text/plain' });
      res.end('absolute target URL required');
    }
  });

  proxyServer.on('connection', (sock) => {
    activeSockets.add(sock);
    sock.on('close', () => activeSockets.delete(sock));
  });

  proxyServer.on('connect', async (req, clientSocket, head) => {
    activeSockets.add(clientSocket);
    clientSocket.on('close', () => activeSockets.delete(clientSocket));
    const [host, rawPort] = String(req.url || '').split(':');
    const port = Number(rawPort || 443);
    const f = activeMode();
    const matched = matchesTarget(host, '/');

    totalTunnels += 1;
    const hStat = bumpHost(host, head ? head.length : 0, 0);
    hStat.tunnels += 1;

    if (matched) {
      f.matchCounter += 1;
      await maybeDelay(f.delayMs);
      if (f.mode === 'blackhole') {
        recordEvent({ kind: 'connect', host, port, fault: 'blackhole' });
        clientSocket.destroy();
        return;
      }
      if (f.mode === 'server-error' && f.everyN > 0 && (f.matchCounter % f.everyN) === 0) {
        recordEvent({ kind: 'connect', host, port, fault: 'connect-refused' });
        clientSocket.write('HTTP/1.1 503 Service Unavailable\r\n\r\n');
        clientSocket.destroy();
        return;
      }
    }

    if (hasMitm && host.toLowerCase().includes(mitmHost)) {
      clientSocket.write('HTTP/1.1 200 Connection Established\r\n\r\n');
      const tlsSock = new tls.TLSSocket(clientSocket, { isServer: true, key: caKeyPem, cert: caCertPem });
      const mitmHttp = http.createServer((mReq, mRes) => {
        const targetUrl = new URL(mReq.url, `https://${host}:${port}`);
        handleHttpTarget(mReq, mRes, targetUrl);
      });
      mitmHttp.emit('connection', tlsSock);
      recordEvent({ kind: 'connect-mitm', host, port });
      return;
    }

    const upstream = net.connect(port, host, () => {
      clientSocket.write('HTTP/1.1 200 Connection Established\r\n\r\n');
      if (head && head.length > 0) upstream.write(head);

      let relayedOut = 0;
      const pipeToClient = (chunk) => {
        if (matched && f.dropAfterBytes > 0 && relayedOut + chunk.length >= f.dropAfterBytes) {
          const take = Math.max(0, f.dropAfterBytes - relayedOut);
          if (take > 0) clientSocket.write(chunk.subarray(0, take));
          bumpHost(host, 0, take);
          recordEvent({ kind: 'connect-drop', host, port, bytesOut: relayedOut + take });
          upstream.destroy();
          clientSocket.destroy();
          return;
        }
        relayedOut += chunk.length;
        bumpHost(host, 0, chunk.length);
        if (matched && f.bandwidthBytesPerSec > 0) {
          upstream.pause();
          clientSocket.write(chunk, () => {
            const wait = Math.max(1, Math.round((chunk.length / f.bandwidthBytesPerSec) * 1000));
            setTimeout(() => {
              if (!upstream.destroyed) upstream.resume();
            }, wait);
          });
        } else {
          clientSocket.write(chunk);
        }
      };

      upstream.on('data', pipeToClient);
      clientSocket.on('data', (chunk) => {
        bumpHost(host, chunk.length, 0);
        if (!upstream.destroyed) upstream.write(chunk);
      });
      upstream.on('end', () => clientSocket.end());
      clientSocket.on('end', () => upstream.end());
      upstream.on('error', () => clientSocket.destroy());
      clientSocket.on('error', () => upstream.destroy());
      recordEvent({ kind: 'connect', host, port, fault: 'pass' });
    });

    upstream.on('error', (err) => {
      recordEvent({ kind: 'connect-error', host, port, error: err.message });
      if (!clientSocket.destroyed) {
        clientSocket.write('HTTP/1.1 502 Bad Gateway\r\n\r\n');
        clientSocket.destroy();
      }
    });
  });

  function currentInfo() {
    const pAddr = proxyServer.address();
    const cAddr = controlServer.address();
    return {
      ok: true,
      proxyPort: pAddr ? pAddr.port : proxyPort,
      controlPort: cAddr ? cAddr.port : controlPort,
      proxyUrl: `http://127.0.0.1:${pAddr ? pAddr.port : proxyPort}`,
      mitmHost: hasMitm ? mitmHost : '',
      faults: activeMode(),
    };
  }

  function currentStats() {
    return {
      ok: true,
      faults: activeMode(),
      totalRequests,
      totalTunnels,
      totalBytesIn,
      totalBytesOut,
      perHost,
      eventCount: events.length,
    };
  }

  const controlServer = http.createServer(async (req, res) => {
    const url = new URL(req.url || '/', 'http://127.0.0.1');
    const chunks = [];
    for await (const c of req) chunks.push(c);
    const bodyText = Buffer.concat(chunks).toString('utf8').trim();
    const sendJson = (code, obj) => {
      res.writeHead(code, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify(obj));
    };

    if (req.method === 'GET' && url.pathname === '/health') {
      sendJson(200, { ok: true });
      return;
    }
    if (req.method === 'GET' && url.pathname === '/info') {
      sendJson(200, currentInfo());
      return;
    }
    if (req.method === 'GET' && url.pathname === '/stats') {
      sendJson(200, currentStats());
      return;
    }
    if (req.method === 'GET' && url.pathname === '/events') {
      sendJson(200, { ok: true, events });
      return;
    }
    if (req.method === 'POST' && url.pathname === '/faults') {
      const cfg = bodyText ? JSON.parse(bodyText) : {};
      const durationSec = Number(cfg.durationSec || 0);
      fault = {
        mode: String(cfg.mode || 'pass'),
        hostFilter: String(cfg.hostFilter || ''),
        pathPrefix: String(cfg.pathPrefix || ''),
        durationSec,
        expiresAtMs: durationSec > 0 ? Date.now() + durationSec * 1000 : 0,
        everyN: Number(cfg.everyN || 0),
        delayMs: Number(cfg.delayMs || 0),
        bandwidthBytesPerSec: Number(cfg.bandwidthBytesPerSec || 0),
        dropAfterBytes: Number(cfg.dropAfterBytes || 0),
        matchCounter: 0,
      };
      recordEvent({ kind: 'fault-armed', mode: fault.mode, durationSec: fault.durationSec, everyN: fault.everyN });
      sendJson(200, { ok: true, faults: fault });
      return;
    }
    if (req.method === 'POST' && url.pathname === '/reset') {
      fault = defaultFaultState();
      totalRequests = 0;
      totalTunnels = 0;
      totalBytesIn = 0;
      totalBytesOut = 0;
      for (const k of Object.keys(perHost)) delete perHost[k];
      events.length = 0;
      sendJson(200, { ok: true });
      return;
    }
    if (req.method === 'POST' && url.pathname === '/shutdown') {
      sendJson(200, { ok: true });
      setImmediate(() => stop());
      return;
    }
    sendJson(404, { ok: false, error: 'not-found' });
  });

  async function start() {
    if (dataDir) await mkdir(dataDir, { recursive: true });
    await new Promise((resolve, reject) => {
      proxyServer.once('error', reject);
      proxyServer.listen(proxyPort, '127.0.0.1', resolve);
    });
    await new Promise((resolve, reject) => {
      controlServer.once('error', reject);
      controlServer.listen(controlPort, '127.0.0.1', resolve);
    });
    const info = currentInfo();
    if (readyFile) {
      await mkdir(dirname(readyFile), { recursive: true });
      await writeFile(readyFile, `${JSON.stringify(info)}\n`, 'utf8');
    }
    return info;
  }

  function stop() {
    for (const s of activeSockets) {
      try { s.destroy(); } catch {}
    }
    proxyServer.close();
    controlServer.close();
  }

  return { start, stop, currentInfo, currentStats };
}

async function runSelfTest() {
  const upstream = http.createServer((req, res) => {
    res.writeHead(200, { 'Content-Type': 'text/plain' });
    res.end('OK-PAYLOAD');
  });
  await new Promise((resolve) => upstream.listen(0, '127.0.0.1', resolve));
  const upPort = upstream.address().port;

  const shaper = createShaperServer({ proxyPort: 0, controlPort: 0 });
  const info = await shaper.start();
  const ctrl = `http://127.0.0.1:${info.controlPort}`;

  const viaProxy = (path, method = 'GET') => new Promise((resolve, reject) => {
    const req = http.request({
      host: '127.0.0.1',
      port: info.proxyPort,
      method,
      path: `http://127.0.0.1:${upPort}${path}`,
      headers: { Host: `127.0.0.1:${upPort}` },
    }, (res) => {
      const chunks = [];
      res.on('data', (c) => chunks.push(c));
      res.on('end', () => resolve({ status: res.statusCode, body: Buffer.concat(chunks) }));
    });
    req.on('error', reject);
    req.end();
  });

  try {
    // 1. Pass-through
    const rPass = await viaProxy('/drive/v3/files');
    assert.equal(rPass.status, 200);
    assert.equal(rPass.body.toString('utf8'), 'OK-PAYLOAD');

    // 2. daily-limit (F13-04)
    await fetch(`${ctrl}/faults`, { method: 'POST', body: JSON.stringify({ mode: 'daily-limit', hostFilter: '127.0.0.1' }) });
    const rDaily = await viaProxy('/upload/drive/v3/files', 'POST');
    assert.equal(rDaily.status, 403);
    assert.equal(JSON.parse(rDaily.body.toString('utf8')).error.errors[0].reason, 'dailyLimitExceeded');

    // 3. rate-limit with auto-expiry (F13-04)
    await fetch(`${ctrl}/faults`, { method: 'POST', body: JSON.stringify({ mode: 'rate-limit', durationSec: 1 }) });
    const rRate1 = await viaProxy('/drive/v3/files');
    assert.equal(rRate1.status, 429);
    await new Promise((r) => setTimeout(r, 1100));
    const rRate2 = await viaProxy('/drive/v3/files');
    assert.equal(rRate2.status, 200);

    // 4. server-error every 3rd request (F13-08)
    await fetch(`${ctrl}/faults`, { method: 'POST', body: JSON.stringify({ mode: 'server-error', everyN: 3 }) });
    const seq = [];
    for (let i = 0; i < 6; i += 1) seq.push((await viaProxy('/upload/drive/v3/files')).status);
    assert.deepEqual(seq, [200, 200, 503, 200, 200, 503]);

    // 5. corrupt-byte (F13-01 / F13-04)
    await fetch(`${ctrl}/faults`, { method: 'POST', body: JSON.stringify({ mode: 'corrupt-byte' }) });
    const rCorrupt = await viaProxy('/drive/v3/files/x');
    assert.equal(rCorrupt.status, 200);
    assert.notEqual(rCorrupt.body.toString('utf8'), 'OK-PAYLOAD');

    // 6. CONNECT tunnel + stats + reset + shutdown
    await fetch(`${ctrl}/faults`, { method: 'POST', body: JSON.stringify({ mode: 'pass' }) });
    const tunnelBody = await new Promise((resolve, reject) => {
      const req = http.request({ host: '127.0.0.1', port: info.proxyPort, method: 'CONNECT', path: `127.0.0.1:${upPort}` });
      req.on('connect', (res, socket) => {
        assert.equal(res.statusCode, 200);
        socket.write(`GET /tunnel HTTP/1.1\r\nHost: 127.0.0.1:${upPort}\r\nConnection: close\r\n\r\n`);
        const chunks = [];
        socket.on('data', (c) => chunks.push(c));
        socket.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
      });
      req.on('error', reject);
      req.end();
    });
    assert.ok(tunnelBody.includes('OK-PAYLOAD'));

    const stats = await (await fetch(`${ctrl}/stats`)).json();
    assert.equal(stats.totalTunnels, 1);
    assert.ok(stats.totalRequests >= 10);
    const evs = await (await fetch(`${ctrl}/events`)).json();
    assert.ok(evs.events.length >= 10);

    await fetch(`${ctrl}/reset`, { method: 'POST' });
    const statsAfterReset = await (await fetch(`${ctrl}/stats`)).json();
    assert.equal(statsAfterReset.totalRequests, 0);
    assert.equal(statsAfterReset.totalTunnels, 0);

    await fetch(`${ctrl}/shutdown`, { method: 'POST' });
    return { ok: true, checks: 7, requestsVerified: stats.totalRequests, tunnelsVerified: stats.totalTunnels };
  } finally {
    shaper.stop();
    upstream.close();
  }
}

async function main() {
  const { cmd, opts } = parseArgs(process.argv.slice(2));
  if (cmd === 'self-test') {
    const res = await runSelfTest();
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'serve') {
    const caCertPem = opts['ca-cert'] ? await readFile(String(opts['ca-cert']), 'utf8') : '';
    const caKeyPem = opts['ca-key'] ? await readFile(String(opts['ca-key']), 'utf8') : '';
    const server = createShaperServer({
      proxyPort: Number(opts['proxy-port'] || 24480),
      controlPort: Number(opts['control-port'] || 24481),
      dataDir: opts['data-dir'] ? String(opts['data-dir']) : '',
      readyFile: opts['ready-file'] ? String(opts['ready-file']) : '',
      mitmHost: opts['mitm-host'] ? String(opts['mitm-host']) : '',
      caCertPem,
      caKeyPem,
    });
    await server.start();
    process.on('SIGINT', () => { server.stop(); process.exit(0); });
    process.on('SIGTERM', () => { server.stop(); process.exit(0); });
    return;
  }
  throw new Error(`unknown command: ${cmd}`);
}

main().catch((err) => {
  process.stderr.write(`${err?.message || String(err)}\n`);
  process.exit(1);
});

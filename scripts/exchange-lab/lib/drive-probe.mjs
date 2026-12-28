// Google Drive appDataFolder probe for FMSWIN-0724 / FMSWIN-0745 (area F13, F4-08, F2-08).
// Uses only Node.js built-ins. Secrets travel on stdin JSON only and are never printed.

import http from 'node:http';
import crypto from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { spawn } from 'node:child_process';
import assert from 'node:assert/strict';

export const DRIVE_APPDATA_SCOPE = 'https://www.googleapis.com/auth/drive.appdata';
const DEFAULT_API_BASE = 'https://www.googleapis.com/drive/v3';
const DEFAULT_UPLOAD_BASE = 'https://www.googleapis.com/upload/drive/v3';
const DEFAULT_AUTH_URL = 'https://accounts.google.com/o/oauth2/v2/auth';
const DEFAULT_TOKEN_URL = 'https://oauth2.googleapis.com/token';
const DEFAULT_REVOKE_URL = 'https://oauth2.googleapis.com/revoke';
const FOLDER_MIME = 'application/vnd.google-apps.folder';
const PROBE_PACKET = Object.freeze({ fmsExchangeLabPacket: '1' });
const PROBE_FILLER = Object.freeze({ fmsExchangeLabFiller: '1' });
const RESUMABLE_THRESHOLD_BYTES = 5 * 1024 * 1024;
const RESUMABLE_CHUNK_BYTES = 8 * 1024 * 1024;

const DEFAULT_TTLS = Object.freeze({
  device: 300,
  resource: 300,
  broadcast: 90,
  request: 900,
});
const MAX_TTL_SECONDS = 24 * 60 * 60;

function base64Url(buf) {
  return Buffer.from(buf).toString('base64').replace(/=+$/g, '').replace(/\+/g, '-').replace(/\//g, '_');
}

function sha256Hex(buf) {
  return crypto.createHash('sha256').update(buf).digest('hex');
}

function newId22() {
  return base64Url(crypto.randomBytes(16));
}

export function validateAuthUrlScope(authUrl) {
  if (!authUrl) return 'empty authorization URL';
  const parsed = new URL(authUrl);
  const scopes = parsed.searchParams.getAll('scope');
  if (scopes.length === 0) return 'authorization URL carries no scope parameter';
  if (scopes.length > 1) return 'authorization URL carries multiple scope parameters';
  if (scopes[0] !== DRIVE_APPDATA_SCOPE) return `authorization URL scope is "${scopes[0]}", expected "${DRIVE_APPDATA_SCOPE}"`;
  return '';
}

export function validateTokenScope(scopeText) {
  if (!scopeText || typeof scopeText !== 'string') return false;
  const parts = scopeText.trim().split(/\s+/).filter(Boolean);
  return parts.length === 1 && parts[0] === DRIVE_APPDATA_SCOPE;
}

export function buildAuthorizationUrl(authBase, clientId, redirectUri, codeChallenge, state) {
  const url = new URL(authBase);
  url.searchParams.set('client_id', clientId);
  url.searchParams.set('redirect_uri', redirectUri);
  url.searchParams.set('response_type', 'code');
  url.searchParams.set('scope', DRIVE_APPDATA_SCOPE);
  url.searchParams.set('code_challenge', codeChallenge);
  url.searchParams.set('code_challenge_method', 'S256');
  url.searchParams.set('state', state);
  url.searchParams.set('access_type', 'offline');
  url.searchParams.set('prompt', 'consent');
  const raw = url.toString();
  const violation = validateAuthUrlScope(raw);
  if (violation) throw new Error(`scope guard refused authorization URL: ${violation}`);
  return raw;
}

async function readStdinJson() {
  if (process.stdin.isTTY) return {};
  const chunks = [];
  for await (const chunk of process.stdin) {
    chunks.push(chunk);
  }
  const text = Buffer.concat(chunks).toString('utf8').trim();
  if (!text) return {};
  return JSON.parse(text);
}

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

function endpointsFromOpts(opts) {
  return {
    apiBase: String(opts['api-base'] || DEFAULT_API_BASE).replace(/\/+$/, ''),
    uploadBase: String(opts['upload-base'] || DEFAULT_UPLOAD_BASE).replace(/\/+$/, ''),
    authUrl: String(opts['auth-url'] || DEFAULT_AUTH_URL),
    tokenUrl: String(opts['token-url'] || DEFAULT_TOKEN_URL),
    revokeUrl: String(opts['revoke-url'] || DEFAULT_REVOKE_URL),
  };
}

function openSystemBrowser(targetUrl) {
  if (process.platform === 'win32') {
    const child = spawn('rundll32.exe', ['url.dll,FileProtocolHandler', targetUrl], { detached: true, stdio: 'ignore', windowsHide: true }); // not cmd start: its & would cut the OAuth URL at the first parameter
    child.unref();
    return;
  }
  const opener = process.platform === 'darwin' ? 'open' : 'xdg-open';
  const child = spawn(opener, [targetUrl], { detached: true, stdio: 'ignore' });
  child.unref();
}

async function postForm(url, params) {
  const body = new URLSearchParams(params).toString();
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
  });
  const text = await res.text();
  let json = {};
  try {
    json = text ? JSON.parse(text) : {};
  } catch {
    json = {};
  }
  return { status: res.status, ok: res.ok, json };
}

async function ensureAccessToken(secrets, ep) {
  if (secrets.accessToken) return secrets.accessToken;
  if (!secrets.clientId || !secrets.clientSecret || !secrets.refreshToken) {
    const err = new Error('missing clientId, clientSecret, or refreshToken');
    err.exitCode = 2;
    throw err;
  }
  const res = await postForm(ep.tokenUrl, {
    refresh_token: secrets.refreshToken,
    client_id: secrets.clientId,
    client_secret: secrets.clientSecret,
    grant_type: 'refresh_token',
  });
  if (!res.ok || !res.json.access_token) {
    const errCode = res.json.error || `HTTP_${res.status}`;
    const err = new Error(`token refresh refused: ${errCode}`);
    err.exitCode = errCode === 'invalid_grant' ? 1 : 2;
    throw err;
  }
  if (res.json.scope && !validateTokenScope(res.json.scope)) {
    throw new Error(`refreshed token carries unexpected scope: ${res.json.scope}`);
  }
  secrets.accessToken = res.json.access_token;
  return secrets.accessToken;
}

async function driveJson(url, token, init = {}) {
  const headers = { Authorization: `Bearer ${token}`, ...(init.headers || {}) };
  const res = await fetch(url, { ...init, headers });
  const driveDate = res.headers.get('date') || '';
  const text = await res.text();
  if (!res.ok) {
    throw new Error(`Drive API HTTP ${res.status} (${url}): ${text.slice(0, 240)}`);
  }
  return { data: text ? JSON.parse(text) : null, driveDate };
}

async function driveBytes(url, token) {
  const res = await fetch(url, { headers: { Authorization: `Bearer ${token}` } });
  const driveDate = res.headers.get('date') || '';
  if (!res.ok) {
    throw new Error(`Drive download HTTP ${res.status} (${url})`);
  }
  const buf = Buffer.from(await res.arrayBuffer());
  return { buf, driveDate };
}

async function listAllAppData(ep, token) {
  const files = [];
  let pageToken = '';
  let driveDate = '';
  do {
    const fields = encodeURIComponent('nextPageToken,files(id,name,mimeType,size,createdTime,modifiedTime,parents,appProperties)');
    let url = `${ep.apiBase}/files?spaces=appDataFolder&pageSize=1000&fields=${fields}`;
    if (pageToken) url += `&pageToken=${encodeURIComponent(pageToken)}`;
    const res = await driveJson(url, token);
    if (!driveDate && res.driveDate) driveDate = res.driveDate;
    if (Array.isArray(res.data?.files)) files.push(...res.data.files);
    pageToken = res.data?.nextPageToken || '';
  } while (pageToken);
  return { files, driveDate };
}

async function createFolder(ep, token, parentId, name, appProperties) {
  const fields = encodeURIComponent('id,name,mimeType,createdTime,modifiedTime,parents');
  const res = await driveJson(`${ep.apiBase}/files?fields=${fields}`, token, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ name, mimeType: FOLDER_MIME, parents: [parentId], appProperties }),
  });
  return res.data;
}

async function uploadSmallFile(ep, token, parentId, name, mimeType, bytesBuf, appProperties = null) {
  const metadata = { name, parents: [parentId] };
  if (appProperties && Object.keys(appProperties).length > 0) metadata.appProperties = appProperties;
  const boundary = `fmsprobe_${crypto.randomBytes(12).toString('hex')}`;
  const head = Buffer.from(
    `--${boundary}\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n${JSON.stringify(metadata)}\r\n` +
    `--${boundary}\r\nContent-Type: ${mimeType || 'application/octet-stream'}\r\n\r\n`,
    'utf8',
  );
  const tail = Buffer.from(`\r\n--${boundary}--\r\n`, 'utf8');
  const payload = Buffer.concat([head, bytesBuf, tail]);
  const fields = encodeURIComponent('id,name,mimeType,size,createdTime,modifiedTime,parents');
  const res = await driveJson(`${ep.uploadBase}/files?uploadType=multipart&fields=${fields}`, token, {
    method: 'POST',
    headers: { 'Content-Type': `multipart/related; boundary=${boundary}` },
    body: payload,
  });
  return res.data;
}

async function uploadResumableZeros(ep, token, parentId, name, mimeType, totalBytes) {
  const fields = encodeURIComponent('id,name,mimeType,size,createdTime,modifiedTime,parents');
  const startUrl = `${ep.uploadBase}/files?uploadType=resumable&fields=${fields}`;
  const startRes = await fetch(startUrl, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${token}`,
      'Content-Type': 'application/json; charset=UTF-8',
      'X-Upload-Content-Type': mimeType || 'application/octet-stream',
      'X-Upload-Content-Length': String(totalBytes),
    },
    body: JSON.stringify({ name, parents: [parentId], appProperties: PROBE_FILLER }),
  });
  if (!startRes.ok) {
    throw new Error(`resumable upload start HTTP ${startRes.status}: ${(await startRes.text()).slice(0, 200)}`);
  }
  const sessionUrl = startRes.headers.get('location');
  if (!sessionUrl) throw new Error('resumable upload returned no Location header');
  let offset = 0;
  let lastData = null;
  while (offset < totalBytes) {
    const chunkLen = Math.min(RESUMABLE_CHUNK_BYTES, totalBytes - offset);
    const chunk = Buffer.alloc(chunkLen, 0x46);
    const end = offset + chunkLen - 1;
    const putRes = await fetch(sessionUrl, {
      method: 'PUT',
      headers: {
        Authorization: `Bearer ${token}`,
        'Content-Type': mimeType || 'application/octet-stream',
        'Content-Range': `bytes ${offset}-${end}/${totalBytes}`,
      },
      body: chunk,
    });
    const text = await putRes.text();
    if (putRes.status === 308) {
      offset += chunkLen;
      continue;
    }
    if (!putRes.ok) {
      throw new Error(`resumable chunk HTTP ${putRes.status}: ${text.slice(0, 200)}`);
    }
    lastData = text ? JSON.parse(text) : null;
    offset += chunkLen;
  }
  return lastData;
}

async function patchFileContent(ep, token, fileId, mimeType, bytesBuf) {
  const fields = encodeURIComponent('id,name,mimeType,size,createdTime,modifiedTime');
  const res = await driveJson(`${ep.uploadBase}/files/${encodeURIComponent(fileId)}?uploadType=media&fields=${fields}`, token, {
    method: 'PATCH',
    headers: { 'Content-Type': mimeType || 'application/octet-stream' },
    body: bytesBuf,
  });
  return res.data;
}

async function deleteDriveFile(ep, token, fileId) {
  const res = await fetch(`${ep.apiBase}/files/${encodeURIComponent(fileId)}`, {
    method: 'DELETE',
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!res.ok && res.status !== 404) {
    throw new Error(`Drive delete HTTP ${res.status} for ${fileId}`);
  }
}

async function ensureQueueFolder(ep, token) {
  const { files } = await listAllAppData(ep, token);
  const existing = files.find((f) => f.mimeType === FOLDER_MIME && f.name === 'cross_device_transfer');
  if (existing) return { folder: existing, files };
  const created = await createFolder(ep, token, 'appDataFolder', 'cross_device_transfer');
  return { folder: created, files };
}

function judgeRecordExpiry(modifiedTime, driveDate, ttlSeconds) {
  const modMs = Date.parse(modifiedTime || '');
  const nowMs = Date.parse(driveDate || '');
  if (!Number.isFinite(modMs) || !Number.isFinite(nowMs)) return 'expired';
  const ttl = ttlSeconds > 0 ? ttlSeconds : 1;
  return (nowMs - modMs) >= ttl * 1000 ? 'expired' : 'live';
}

function parseRecordName(name) {
  const m = /^fmsx-(device|resource|broadcast|request)-([A-Za-z0-9_-]{22})\.json$/.exec(name || '');
  if (!m) return null;
  return { kind: m[1], id: m[2] };
}

async function runInspect(ep, token) {
  const { files, driveDate } = await listAllAppData(ep, token);
  const queueRoots = files.filter((f) => f.mimeType === FOLDER_MIME && f.name === 'cross_device_transfer');
  const queueRootIds = new Set(queueRoots.map((f) => f.id));
  const packetFolders = files.filter((f) => f.mimeType === FOLDER_MIME && Array.isArray(f.parents) && f.parents.some((p) => queueRootIds.has(p)));
  const packetFolderIds = new Set(packetFolders.map((f) => f.id));

  const records = [];
  const fillers = [];
  const otherFiles = [];
  const childrenByParent = new Map();

  for (const f of files) {
    if (queueRootIds.has(f.id) || packetFolderIds.has(f.id)) continue;
    const parentPacket = Array.isArray(f.parents) ? f.parents.find((p) => packetFolderIds.has(p)) : null;
    if (parentPacket) {
      if (!childrenByParent.has(parentPacket)) childrenByParent.set(parentPacket, []);
      childrenByParent.get(parentPacket).push(f);
      continue;
    }
    const recMeta = parseRecordName(f.name);
    if (recMeta) {
      const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(f.id)}?alt=media`, token);
      let decoded = null;
      let decodeError = '';
      try {
        decoded = JSON.parse(buf.toString('utf8'));
      } catch {
        decodeError = 'malformed-json';
      }
      const rawTtl = Number(decoded?.ttlSeconds);
      const ttlSeconds = Number.isInteger(rawTtl) && rawTtl > 0 && rawTtl <= MAX_TTL_SECONDS
        ? rawTtl
        : DEFAULT_TTLS[recMeta.kind];
      const rec = decoded?.record && typeof decoded.record === 'object' && !Array.isArray(decoded.record) ? decoded.record : null;
      const state = judgeRecordExpiry(f.modifiedTime, driveDate, ttlSeconds);
      records.push({
        fileId: f.id,
        name: f.name,
        kind: recMeta.kind,
        recordId: recMeta.id,
        schemaVersion: decoded?.schemaVersion ?? null,
        writtenAt: decoded?.writtenAt || '',
        modifiedTime: f.modifiedTime || '',
        ttlSeconds,
        state,
        decodeError,
        hasAccess: recMeta.kind === 'resource' ? Boolean(rec && Object.prototype.hasOwnProperty.call(rec, 'access')) : false,
        e2eKeyPresent: recMeta.kind === 'device' ? Boolean(rec && typeof rec.e2eKey === 'string' && rec.e2eKey.length > 0) : false,
        capabilities: Array.isArray(rec?.capabilities) ? rec.capabilities : [],
        deviceName: typeof rec?.deviceName === 'string' ? rec.deviceName : '',
        resourceName: typeof rec?.name === 'string' ? rec.name : '',
        presence: typeof rec?.presence === 'string' ? rec.presence : '',
      });
      continue;
    }
    if (isLabFiller(f)) {
      fillers.push({ fileId: f.id, name: f.name, size: Number(f.size || 0), modifiedTime: f.modifiedTime || '' });
      continue;
    }
    otherFiles.push({ fileId: f.id, name: f.name, mimeType: f.mimeType, size: Number(f.size || 0), modifiedTime: f.modifiedTime || '' });
  }

  const queue = [];
  for (const folder of packetFolders) {
    const children = childrenByParent.get(folder.id) || [];
    const manifests = children.filter((c) => c.name === 'manifest.json');
    const manifestFile = manifests.length === 1 ? manifests[0] : null;
    const payloads = children
      .filter((c) => c.name !== 'manifest.json')
      .map((c) => ({
        fileId: c.id,
        name: c.name,
        mimeType: c.mimeType,
        size: Number(c.size || 0),
        createdTime: c.createdTime || '',
        modifiedTime: c.modifiedTime || '',
      }));
    let manifest = null;
    let manifestError = '';
    if (manifestFile) {
      const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(manifestFile.id)}?alt=media`, token);
      try {
        manifest = JSON.parse(buf.toString('utf8'));
      } catch {
        manifestError = 'malformed-json';
      }
    }
    let manifestAfterPayloads = null;
    if (manifestFile) {
      if (payloads.length === 0) {
        manifestAfterPayloads = true;
      } else {
        const manMs = Date.parse(manifestFile.createdTime || '');
        const maxPayloadMs = Math.max(...payloads.map((p) => Date.parse(p.createdTime || '')));
        manifestAfterPayloads = Number.isFinite(manMs) && Number.isFinite(maxPayloadMs) ? manMs >= maxPayloadMs : false;
      }
    }
    queue.push({
      folderId: folder.id,
      folderName: folder.name,
      probeOwned: folder.appProperties?.fmsExchangeLabPacket === PROBE_PACKET.fmsExchangeLabPacket,
      folderCreatedTime: folder.createdTime || '',
      manifestFileId: manifestFile?.id || '',
      manifestCreatedTime: manifestFile?.createdTime || '',
      manifestAfterPayloads,
      manifestError,
      payloads,
      manifest: manifest ? {
        packetId: manifest.packetId || '',
        schemaVersion: manifest.schemaVersion ?? 1,
        payloadKind: manifest.payloadKind || '',
        senderDeviceId: manifest.senderDeviceId || '',
        senderDeviceName: manifest.senderDeviceName || '',
        targetDeviceId: manifest.targetDeviceId || '',
        targetDeviceName: manifest.targetDeviceName || '',
        fileNames: Array.isArray(manifest.fileNames) ? manifest.fileNames : [],
        files: Array.isArray(manifest.files) ? manifest.files : [],
        totalSizeBytes: Number(manifest.totalSizeBytes || 0),
        ttlDays: manifest.ttlDays ?? null,
        ttlSeconds: manifest.ttlSeconds ?? null,
        inReplyTo: manifest.inReplyTo || '',
        clipKind: manifest.clipKind || '',
        outcome: manifest.outcome || '',
        reason: manifest.reason || '',
        asOf: manifest.asOf || '',
        final: Boolean(manifest.final),
        hasCommand: Object.prototype.hasOwnProperty.call(manifest, 'command') && manifest.command !== null,
        commandIsObject: Boolean(manifest.command && typeof manifest.command === 'object' && !Array.isArray(manifest.command)),
        hasResult: Object.prototype.hasOwnProperty.call(manifest, 'result') && manifest.result !== null,
        hasRequest: Object.prototype.hasOwnProperty.call(manifest, 'request') && manifest.request !== null,
      } : null,
    });
  }

  return {
    ok: true,
    driveDate,
    totalFiles: files.length,
    queueFolderCount: queueRoots.length,
    records,
    queue,
    fillers,
    otherFiles,
  };
}

async function runSignIn(ep, secrets, opts) {
  if (!secrets.clientId || !secrets.clientSecret) {
    const err = new Error('missing clientId or clientSecret on stdin');
    err.exitCode = 2;
    throw err;
  }
  const verifier = base64Url(crypto.randomBytes(32));
  const challenge = base64Url(crypto.createHash('sha256').update(verifier, 'ascii').digest());
  const state = base64Url(crypto.randomBytes(16));
  const waitMs = Math.max(5, Number(opts['wait-sec'] || 300)) * 1000;

  let resolveRedirect;
  const redirectPromise = new Promise((resolve) => {
    resolveRedirect = resolve;
  });

  const server = http.createServer((req, res) => {
    const reqUrl = new URL(req.url || '/', 'http://127.0.0.1');
    const q = reqUrl.searchParams;
    if (!q.has('state') && !q.has('code') && !q.has('error')) {
      res.writeHead(404);
      res.end();
      return;
    }
    res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
    res.end('<html><body><p>Exchange lab Drive probe sign-in complete. You can close this tab.</p></body></html>');
    resolveRedirect({
      state: q.get('state') || '',
      code: q.get('code') || '',
      error: q.get('error') || '',
    });
  });

  await new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(0, '127.0.0.1', resolve);
  });

  try {
    const { port } = server.address();
    const redirectUri = `http://127.0.0.1:${port}/`;
    const authUrl = buildAuthorizationUrl(ep.authUrl, secrets.clientId, redirectUri, challenge, state);
    if (!opts['no-browser']) {
      openSystemBrowser(authUrl);
    }
    const redirect = await Promise.race([
      redirectPromise,
      new Promise((_, reject) => setTimeout(() => reject(new Error('OAuth redirect timed out')), waitMs).unref()),
    ]);
    if (redirect.error) {
      throw new Error(`consent refused: ${redirect.error}`);
    }
    if (redirect.state !== state || !redirect.code) {
      throw new Error('OAuth redirect state mismatch or missing code');
    }
    const tokenRes = await postForm(ep.tokenUrl, {
      code: redirect.code,
      client_id: secrets.clientId,
      client_secret: secrets.clientSecret,
      redirect_uri: redirectUri,
      grant_type: 'authorization_code',
      code_verifier: verifier,
    });
    if (!tokenRes.ok || !tokenRes.json.access_token || !tokenRes.json.refresh_token) {
      throw new Error(`token exchange failed: ${tokenRes.json.error || `HTTP_${tokenRes.status}`}`);
    }
    if (!validateTokenScope(tokenRes.json.scope)) {
      await postForm(ep.revokeUrl, { token: tokenRes.json.refresh_token }).catch(() => {});
      throw new Error(`granted scope "${tokenRes.json.scope}" is not strictly "${DRIVE_APPDATA_SCOPE}"`);
    }
    return {
      ok: true,
      refreshToken: tokenRes.json.refresh_token,
      expiresIn: Number(tokenRes.json.expires_in || 3600),
      scope: tokenRes.json.scope,
    };
  } finally {
    server.close();
  }
}

function isLabFiller(file) {
  return file.appProperties?.fmsExchangeLabFiller === PROBE_FILLER.fmsExchangeLabFiller &&
    file.mimeType === 'application/octet-stream' &&
    /^fmsx-lab-filler-\d{14}-[a-f0-9]{6}\.bin$/.test(file.name);
}

function isLabPacket(packet, labDeviceIds) {
  return packet.probeOwned || (packet.manifest?.packetId === packet.folderName &&
    labDeviceIds.has(packet.manifest.senderDeviceId));
}

function requireLabTarget(targetId, labDeviceIds) {
  if (!labDeviceIds.has(targetId)) {
    throw new Error('an explicit target ID listed in driveDeviceIds in the private lab node map is required');
  }
}

function requireLabPacketTarget(packet, labDeviceIds) {
  if (!isLabPacket(packet, labDeviceIds) || packet.manifest?.payloadKind === 'CLIPBOARD') {
    throw new Error('only lab-owned, non-clipboard packets may be modified');
  }
  requireLabTarget(packet.manifest?.targetDeviceId, labDeviceIds);
}

async function runCleanQueue(ep, token, includeFillers, labDeviceIds) {
  const state = await runInspect(ep, token);
  let deletedPackets = 0;
  const preservedPackets = [];
  for (const packet of state.queue) {
    if (!isLabPacket(packet, labDeviceIds)) {
      preservedPackets.push({ packetId: packet.folderName, folderId: packet.folderId });
      continue;
    }
    await deleteDriveFile(ep, token, packet.folderId);
    deletedPackets += 1;
  }
  let deletedFillers = 0;
  if (includeFillers) {
    for (const filler of state.fillers) {
      await deleteDriveFile(ep, token, filler.fileId);
      deletedFillers += 1;
    }
  }
  return { ok: true, queueState: 'no lab packets', deletedPackets, deletedFillers, preservedPackets };
}

async function runCorruptPayload(ep, token, packetId, fileName, labDeviceIds) {
  const state = await runInspect(ep, token);
  const pkt = state.queue.find((p) => p.folderName === packetId || p.manifest?.packetId === packetId);
  if (!pkt) throw new Error(`packet not found: ${packetId}`);
  requireLabPacketTarget(pkt, labDeviceIds);
  const target = fileName ? pkt.payloads.find((p) => p.name === fileName) : pkt.payloads[0];
  if (!target) throw new Error(`payload file not found in packet ${packetId}`);
  const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(target.fileId)}?alt=media`, token);
  if (buf.length === 0) throw new Error(`cannot flip byte in empty payload ${target.name}`);
  const before = sha256Hex(buf);
  const modified = Buffer.from(buf);
  modified[0] ^= 0xff;
  const after = sha256Hex(modified);
  await patchFileContent(ep, token, target.fileId, target.mimeType || 'application/octet-stream', modified);
  return {
    ok: true,
    packetId: pkt.folderName,
    fileId: target.fileId,
    fileName: target.name,
    bytes: modified.length,
    sha256Before: before,
    sha256After: after,
  };
}

async function runWriteRequest(ep, token, opts) {
  const packetId = String(opts['packet-id'] || newId22());
  const action = String(opts['request-action'] || 'list');
  const resourceId = String(opts['resource-id'] || '');
  if (!resourceId) throw new Error('--resource-id is required for write-request');
  const requestObj = { action, resourceId };
  if (action === 'list' || action === 'changes') {
    requestObj.path = opts.path === true ? '' : String(opts.path ?? '');
  }
  if (action === 'changes' && opts['modified-after']) {
    requestObj.modifiedAfter = String(opts['modified-after']);
  }
  if (action === 'fetch') {
    requestObj.paths = opts['paths-json'] ? JSON.parse(String(opts['paths-json'])) : [];
  }
  const { folder: queueFolder } = await ensureQueueFolder(ep, token);
  const pktFolder = await createFolder(ep, token, queueFolder.id, packetId, PROBE_PACKET);
  const manifest = {
    packetId,
    schemaVersion: 2,
    createdAtEpochMs: Date.now(),
    senderDeviceName: String(opts['sender-name'] || 'lab-drive-probe'),
    targetDeviceName: opts['target-name'] ? String(opts['target-name']) : null,
    senderDeviceId: String(opts['sender-id'] || newId22()),
    targetDeviceId: opts['target-id'] ? String(opts['target-id']) : '',
    payloadKind: 'REQUEST',
    fileNames: [],
    totalSizeBytes: 0,
    ttlDays: 7,
    ttlSeconds: Number(opts['ttl-seconds'] || 900),
    status: 'PENDING',
    request: requestObj,
  };
  const manBuf = Buffer.from(JSON.stringify(manifest), 'utf8');
  const manFile = await uploadSmallFile(ep, token, pktFolder.id, 'manifest.json', 'application/json', manBuf);
  return { ok: true, packetId, folderId: pktFolder.id, manifestFileId: manFile.id, request: requestObj };
}

async function runWriteReply(ep, token, opts) {
  const packetId = String(opts['packet-id'] || newId22());
  const inReplyTo = String(opts['in-reply-to'] || '');
  if (!inReplyTo) throw new Error('--in-reply-to is required for write-reply');
  const { folder: queueFolder } = await ensureQueueFolder(ep, token);
  const pktFolder = await createFolder(ep, token, queueFolder.id, packetId, PROBE_PACKET);

  const payloads = opts['payload-json']
    ? JSON.parse(String(opts['payload-json']))
    : [{ name: String(opts['file-name'] || 'unrequested.txt'), text: String(opts.text || 'probe unrequested payload') }];

  const fileNames = [];
  const filesMeta = [];
  let totalBytes = 0;
  for (const item of payloads) {
    const buf = item.contentBase64 ? Buffer.from(item.contentBase64, 'base64') : Buffer.from(String(item.text || ''), 'utf8');
    await uploadSmallFile(ep, token, pktFolder.id, item.name, item.mimeType || 'application/octet-stream', buf);
    fileNames.push(item.name);
    filesMeta.push({ name: item.name, size: buf.length, sha256: sha256Hex(buf), mimeType: item.mimeType || 'application/octet-stream' });
    totalBytes += buf.length;
  }

  const manifest = {
    packetId,
    schemaVersion: 2,
    createdAtEpochMs: Date.now(),
    senderDeviceName: String(opts['sender-name'] || 'lab-drive-probe'),
    targetDeviceName: opts['target-name'] ? String(opts['target-name']) : null,
    senderDeviceId: String(opts['sender-id'] || newId22()),
    targetDeviceId: opts['target-id'] ? String(opts['target-id']) : '',
    payloadKind: 'REPLY',
    fileNames,
    files: filesMeta,
    totalSizeBytes: totalBytes,
    ttlDays: 7,
    ttlSeconds: Number(opts['ttl-seconds'] || 86400),
    status: 'PENDING',
    inReplyTo,
    outcome: String(opts.outcome || 'ok'),
    asOf: String(opts['as-of'] || new Date().toISOString().replace(/\.\d{3}Z$/, 'Z')),
    final: opts.final === false || opts.final === 'false' ? false : true,
  };
  if (opts.reason) manifest.reason = String(opts.reason);
  const manBuf = Buffer.from(JSON.stringify(manifest), 'utf8');
  const manFile = await uploadSmallFile(ep, token, pktFolder.id, 'manifest.json', 'application/json', manBuf);
  return { ok: true, packetId, folderId: pktFolder.id, manifestFileId: manFile.id, fileNames };
}

async function runWriteCommand(ep, token, opts, labDeviceIds) {
  const mode = String(opts.mode || 'clear');
  const packetId = String(opts['packet-id'] || newId22());
  const state = (mode === 'moved' || mode === 'duplicate' || (mode === 'wrong-key' && !opts['target-key-b64']))
    ? await runInspect(ep, token)
    : null;

  let sourceManifest = null;
  if (opts['source-packet-id'] && state) {
    const src = state.queue.find((p) => p.folderName === opts['source-packet-id'] || p.manifest?.packetId === opts['source-packet-id']);
    if (!src || !src.manifestFileId) throw new Error(`source command packet not found: ${opts['source-packet-id']}`);
    requireLabPacketTarget(src, labDeviceIds);
    const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(src.manifestFileId)}?alt=media`, token);
    sourceManifest = JSON.parse(buf.toString('utf8'));
  }

  let commandValue = null;
  let targetDeviceId = opts['target-id'] ? String(opts['target-id']) : (sourceManifest?.targetDeviceId || '');
  let targetDeviceName = opts['target-name'] ? String(opts['target-name']) : (sourceManifest?.targetDeviceName || null);
  let senderDeviceId = opts['sender-id'] ? String(opts['sender-id']) : (sourceManifest?.senderDeviceId || newId22());
  let senderDeviceName = opts['sender-name'] ? String(opts['sender-name']) : (sourceManifest?.senderDeviceName || 'lab-drive-probe');

  if (mode === 'clear') {
    commandValue = { v: 1, verb: String(opts.verb || 'device.status'), args: {}, clearText: true };
  } else if (mode === 'moved' || mode === 'duplicate' || mode === 'expired') {
    if (opts['box-file']) {
      commandValue = JSON.parse(await readFile(String(opts['box-file']), 'utf8'));
    } else if (sourceManifest && Object.prototype.hasOwnProperty.call(sourceManifest, 'command')) {
      commandValue = sourceManifest.command;
    } else if (mode === 'expired') {
      commandValue = { v: 1, verb: 'device.status', args: {}, expiredProbe: true };
    } else {
      throw new Error(`--source-packet-id or --box-file is required for mode "${mode}"`);
    }
  } else if (mode === 'wrong-key') {
    const agentClientDir = String(opts['agent-client-dir'] || '');
    if (!agentClientDir) throw new Error('--agent-client-dir is required for mode "wrong-key"');
    if (!targetDeviceId) throw new Error('--target-id is required for mode "wrong-key"');
    let targetKeyB64 = String(opts['target-key-b64'] || '');
    if (!targetKeyB64 && state) {
      const devFile = state.records.find((r) => r.kind === 'device' && r.recordId === targetDeviceId);
      if (devFile) {
        const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(devFile.fileId)}?alt=media`, token);
        targetKeyB64 = JSON.parse(buf.toString('utf8'))?.record?.e2eKey || '';
      }
    }
    if (!targetKeyB64) throw new Error(`target e2eKey not found for device ${targetDeviceId}`);
    const load = (...parts) => import(pathToFileURL(join(agentClientDir, ...parts)).href);
    const { fromBase64Url } = await load('..', 'web', 'data', 'e2e', 'bytes.js');
    const { boxContext, sealBox } = await load('..', 'web', 'data', 'e2e', 'sealed-box.js');
    const { generateAgentKeyPair, importAgentPrivateKey } = await load('key-vault.js');
    const fakePair = await generateAgentKeyPair();
    const sender = {
      deviceId: senderDeviceId,
      privateKey: await importAgentPrivateKey(fakePair.privateKeyJwk),
      publicKey: fakePair.publicKey,
    };
    const { box } = await sealBox({
      payload: {
        v: 1,
        verb: String(opts.verb || 'device.status'),
        args: {},
        issuedAt: new Date().toISOString().replace(/\.\d{3}Z$/, 'Z'),
        ttlSeconds: Number(opts['ttl-seconds'] || 120),
      },
      context: boxContext.command(packetId),
      sender,
      recipients: [{ deviceId: targetDeviceId, publicKey: fromBase64Url(targetKeyB64) }],
    });
    commandValue = box;
  } else {
    throw new Error(`unknown write-command mode: ${mode}`);
  }

  const effectivePacketId = mode === 'duplicate' && !opts['packet-id'] && sourceManifest?.packetId
    ? sourceManifest.packetId
    : packetId;

  const { folder: queueFolder } = await ensureQueueFolder(ep, token);
  const pktFolder = await createFolder(ep, token, queueFolder.id, effectivePacketId, PROBE_PACKET);
  const manifest = {
    packetId: effectivePacketId,
    schemaVersion: 2,
    createdAtEpochMs: Date.now(),
    senderDeviceName,
    targetDeviceName,
    senderDeviceId,
    targetDeviceId,
    payloadKind: 'COMMAND_REQUEST',
    fileNames: [],
    totalSizeBytes: 0,
    ttlDays: 7,
    ttlSeconds: Number(opts['ttl-seconds'] || (mode === 'expired' ? 5 : 900)),
    status: 'PENDING',
    command: commandValue,
  };
  const manBuf = Buffer.from(JSON.stringify(manifest), 'utf8');
  const manFile = await uploadSmallFile(ep, token, pktFolder.id, 'manifest.json', 'application/json', manBuf);
  return { ok: true, mode, packetId: effectivePacketId, folderId: pktFolder.id, manifestFileId: manFile.id };
}

async function runWriteClipboard(ep, token, opts) {
  const packetId = String(opts['packet-id'] || newId22());
  const text = String(opts.text ?? 'ExchangeLab clipboard probe text\n');
  const buf = Buffer.from(text, 'utf8');
  const { folder: queueFolder } = await ensureQueueFolder(ep, token);
  const pktFolder = await createFolder(ep, token, queueFolder.id, packetId, PROBE_PACKET);
  await uploadSmallFile(ep, token, pktFolder.id, 'clipboard.txt', 'text/plain', buf);
  const manifest = {
    packetId,
    schemaVersion: 2,
    createdAtEpochMs: Date.now(),
    senderDeviceName: String(opts['sender-name'] || 'lab-drive-probe'),
    targetDeviceName: null,
    senderDeviceId: String(opts['sender-id'] || newId22()),
    payloadKind: 'CLIPBOARD',
    clipKind: 'text',
    fileNames: ['clipboard.txt'],
    files: [{ name: 'clipboard.txt', size: buf.length, sha256: sha256Hex(buf), mimeType: 'text/plain' }],
    totalSizeBytes: buf.length,
    ttlDays: 7,
    status: 'PENDING',
  };
  const manBuf = Buffer.from(JSON.stringify(manifest), 'utf8');
  const manFile = await uploadSmallFile(ep, token, pktFolder.id, 'manifest.json', 'application/json', manBuf);
  return { ok: true, packetId, folderId: pktFolder.id, manifestFileId: manFile.id, bytes: buf.length, sha256: sha256Hex(buf) };
}

async function runMutateUnknown(ep, token, opts, labDeviceIds) {
  if (opts['file-id']) {
    const fileId = String(opts['file-id']);
    const state = await runInspect(ep, token);
    if (!state.records.some((r) => r.fileId === fileId && r.kind === 'device' && labDeviceIds.has(r.recordId))) {
      throw new Error('only a configured lab device record may be modified');
    }
    const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(fileId)}?alt=media`, token);
    const json = JSON.parse(buf.toString('utf8'));
    json.labUnknownField = 'fmswin-0745-probe';
    if (json.record && typeof json.record === 'object') json.record.labUnknownRecordField = 1;
    await patchFileContent(ep, token, fileId, 'application/json', Buffer.from(JSON.stringify(json), 'utf8'));
    return { ok: true, target: 'record', fileId };
  }
  if (opts['packet-id']) {
    const state = await runInspect(ep, token);
    const pkt = state.queue.find((p) => p.folderName === opts['packet-id'] || p.manifest?.packetId === opts['packet-id']);
    if (!pkt || !pkt.manifestFileId) throw new Error(`packet not found: ${opts['packet-id']}`);
    requireLabPacketTarget(pkt, labDeviceIds);
    const { buf } = await driveBytes(`${ep.apiBase}/files/${encodeURIComponent(pkt.manifestFileId)}?alt=media`, token);
    const json = JSON.parse(buf.toString('utf8'));
    json.labUnknownField = 'fmswin-0745-probe';
    await patchFileContent(ep, token, pkt.manifestFileId, 'application/json', Buffer.from(JSON.stringify(json), 'utf8'));
    return { ok: true, target: 'manifest', packetId: pkt.folderName, fileId: pkt.manifestFileId };
  }
  const packetId = newId22();
  const { folder: queueFolder } = await ensureQueueFolder(ep, token);
  const pktFolder = await createFolder(ep, token, queueFolder.id, packetId, PROBE_PACKET);
  const manifest = {
    packetId,
    schemaVersion: 2,
    createdAtEpochMs: Date.now(),
    senderDeviceName: 'lab-drive-probe',
    targetDeviceName: null,
    targetDeviceId: opts['target-id'],
    payloadKind: 'LAB_UNKNOWN_KIND',
    fileNames: [],
    totalSizeBytes: 0,
    ttlDays: 7,
    status: 'PENDING',
    labUnknownField: true,
  };
  const manFile = await uploadSmallFile(ep, token, pktFolder.id, 'manifest.json', 'application/json', Buffer.from(JSON.stringify(manifest), 'utf8'));
  return { ok: true, target: 'unknown-kind-packet', packetId, folderId: pktFolder.id, manifestFileId: manFile.id };
}

function requireSeparateAccount(requested, configured) {
  const email = typeof requested === 'string' ? requested.trim().toLowerCase() : '';
  if (!/^[^\s@]+@[^\s@]+$/.test(email) || email !== configured?.trim().toLowerCase()) {
    throw new Error('FillQuota requires -SeparateAccount matching the disposable lab.driveQuotaTestAccount in the private node map');
  }
  return email;
}

async function runFillQuota(ep, token, bytesCount, requested, configured) {
  const expectedEmail = requireSeparateAccount(requested, configured);
  const bytes = Number(bytesCount);
  if (!Number.isSafeInteger(bytes) || bytes <= 0) throw new Error('--bytes must be a positive integer');
  const fields = encodeURIComponent('user(emailAddress)');
  const { data } = await driveJson(`${ep.apiBase}/about?fields=${fields}`, token);
  if (data?.user?.emailAddress?.trim().toLowerCase() !== expectedEmail) {
    throw new Error('FillQuota refused: Drive is not signed in to the named disposable account');
  }
  const stamp = new Date().toISOString().replace(/[-:T.Z]/g, '').slice(0, 14);
  const name = `fmsx-lab-filler-${stamp}-${crypto.randomBytes(3).toString('hex')}.bin`;
  const created = bytes <= RESUMABLE_THRESHOLD_BYTES
    ? await uploadSmallFile(ep, token, 'appDataFolder', name, 'application/octet-stream', Buffer.alloc(bytes, 0x46), PROBE_FILLER)
    : await uploadResumableZeros(ep, token, 'appDataFolder', name, 'application/octet-stream', bytes);
  return { ok: true, fileId: created.id, name, bytes };
}

// ------------------------------------------------------------------ self-test on loopback mock Drive v3

async function runSelfTest() {
  const store = new Map();
  let nextId = 1;
  let clockMs = Date.parse('2026-12-13T12:00:00Z');
  const quotaLimit = 10 * 1024 * 1024;
  const issuedCodes = new Map();
  const sessions = new Map();

  const calcUsage = () => {
    let sum = 0;
    for (const f of store.values()) {
      if (f.mimeType !== FOLDER_MIME) sum += f.content.length;
    }
    return sum;
  };

  const metadataOf = (f) => ({
    id: f.id,
    name: f.name,
    mimeType: f.mimeType,
    size: f.mimeType === FOLDER_MIME ? undefined : String(f.content.length),
    createdTime: f.createdTime,
    modifiedTime: f.modifiedTime,
    parents: f.parents,
    appProperties: f.appProperties,
  });

  const parseMultipart = (contentType, bodyBuf) => {
    const m = /boundary=([^\s;]+)/.exec(contentType || '');
    assert.ok(m, 'multipart boundary present');
    const sep = `--${m[1]}`;
    const raw = bodyBuf.toString('latin1');
    const parts = raw.split(sep).slice(1, -1);
    assert.equal(parts.length, 2, 'two multipart parts');
    const splitPart = (p) => {
      const idx = p.indexOf('\r\n\r\n');
      const header = p.slice(0, idx);
      const bodyStr = p.slice(idx + 4).replace(/\r\n$/, '');
      return { header, body: Buffer.from(bodyStr, 'latin1') };
    };
    const meta = JSON.parse(splitPart(parts[0]).body.toString('utf8'));
    const media = splitPart(parts[1]);
    const ctMatch = /Content-Type:\s*([^\r\n]+)/i.exec(media.header);
    return { meta, mimeType: ctMatch ? ctMatch[1].trim() : 'application/octet-stream', content: media.body };
  };

  const server = http.createServer(async (req, res) => {
    const chunks = [];
    for await (const c of req) chunks.push(c);
    const bodyBuf = Buffer.concat(chunks);
    const url = new URL(req.url || '/', 'http://127.0.0.1');
    const dateHdr = new Date(clockMs).toUTCString();

    if (req.method === 'POST' && url.pathname === '/oauth/token') {
      const form = new URLSearchParams(bodyBuf.toString('utf8'));
      const grant = form.get('grant_type');
      if (grant === 'authorization_code') {
        const entry = issuedCodes.get(form.get('code'));
        if (!entry) {
          res.writeHead(400, { 'Content-Type': 'application/json' });
          res.end(JSON.stringify({ error: 'invalid_grant' }));
          return;
        }
        res.writeHead(200, { 'Content-Type': 'application/json' });
        res.end(JSON.stringify({ access_token: 'mock-access', refresh_token: 'mock-refresh', expires_in: 3600, scope: entry.scope }));
        return;
      }
      if (grant === 'refresh_token' && form.get('refresh_token') === 'mock-refresh') {
        res.writeHead(200, { 'Content-Type': 'application/json' });
        res.end(JSON.stringify({ access_token: 'mock-access', expires_in: 3600, scope: DRIVE_APPDATA_SCOPE }));
        return;
      }
      res.writeHead(400, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify({ error: 'invalid_grant' }));
      return;
    }

    if (req.method === 'GET' && url.pathname === '/drive/v3/about') {
      res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
      res.end(JSON.stringify({ user: { emailAddress: 'disposable@example.test' },
        storageQuota: { limit: String(quotaLimit), usage: String(calcUsage()) } }));
      return;
    }

    if (req.method === 'GET' && url.pathname === '/drive/v3/files') {
      res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
      res.end(JSON.stringify({ files: Array.from(store.values()).map(metadataOf) }));
      return;
    }

    if (req.method === 'POST' && url.pathname === '/drive/v3/files') {
      const meta = JSON.parse(bodyBuf.toString('utf8'));
      clockMs += 1000;
      const nowIso = new Date(clockMs).toISOString();
      const id = `f${nextId++}`;
      const f = {
        id,
        name: meta.name,
        mimeType: meta.mimeType || FOLDER_MIME,
        parents: meta.parents || ['appDataFolder'],
        createdTime: nowIso,
        modifiedTime: nowIso,
        appProperties: meta.appProperties,
        content: Buffer.alloc(0),
      };
      store.set(id, f);
      res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
      res.end(JSON.stringify(metadataOf(f)));
      return;
    }

    if (req.method === 'POST' && url.pathname === '/upload/drive/v3/files') {
      const uploadType = url.searchParams.get('uploadType');
      if (uploadType === 'multipart') {
        const { meta, mimeType, content } = parseMultipart(req.headers['content-type'], bodyBuf);
        clockMs += 1000;
        const nowIso = new Date(clockMs).toISOString();
        const id = `f${nextId++}`;
        const f = {
          id,
          name: meta.name,
          mimeType,
          parents: meta.parents || ['appDataFolder'],
          appProperties: meta.appProperties,
          createdTime: nowIso,
          modifiedTime: nowIso,
          content,
        };
        store.set(id, f);
        res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
        res.end(JSON.stringify(metadataOf(f)));
        return;
      }
      if (uploadType === 'resumable') {
        const meta = JSON.parse(bodyBuf.toString('utf8'));
        const sid = `s${nextId++}`;
        sessions.set(sid, { meta, mimeType: req.headers['x-upload-content-type'] || 'application/octet-stream', parts: [] });
        const host = req.headers.host;
        res.writeHead(200, { Location: `http://${host}/upload/session/${sid}`, Date: dateHdr });
        res.end();
        return;
      }
    }

    if (req.method === 'PUT' && url.pathname.startsWith('/upload/session/')) {
      const sid = url.pathname.split('/').pop();
      const sess = sessions.get(sid);
      assert.ok(sess, 'resumable session exists');
      sess.parts.push(bodyBuf);
      const cr = /bytes (\d+)-(\d+)\/(\d+)/.exec(req.headers['content-range'] || '');
      const end = Number(cr[2]);
      const total = Number(cr[3]);
      if (end + 1 < total) {
        res.writeHead(308, { Date: dateHdr });
        res.end();
        return;
      }
      clockMs += 1000;
      const nowIso = new Date(clockMs).toISOString();
      const id = `f${nextId++}`;
      const f = {
        id,
        name: sess.meta.name,
        mimeType: sess.mimeType,
        parents: sess.meta.parents || ['appDataFolder'],
        createdTime: nowIso,
        modifiedTime: nowIso,
        content: Buffer.concat(sess.parts),
      };
      store.set(id, f);
      sessions.delete(sid);
      res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
      res.end(JSON.stringify(metadataOf(f)));
      return;
    }

    if (url.pathname.startsWith('/drive/v3/files/')) {
      const id = decodeURIComponent(url.pathname.split('/').pop());
      const f = store.get(id);
      if (!f) {
        res.writeHead(404);
        res.end();
        return;
      }
      if (req.method === 'GET' && url.searchParams.get('alt') === 'media') {
        res.writeHead(200, { 'Content-Type': f.mimeType || 'application/octet-stream', Date: dateHdr });
        res.end(f.content);
        return;
      }
      if (req.method === 'DELETE') {
        const toDelete = [id];
        for (const item of store.values()) {
          if (Array.isArray(item.parents) && item.parents.includes(id)) toDelete.push(item.id);
        }
        for (const delId of toDelete) store.delete(delId);
        res.writeHead(204, { Date: dateHdr });
        res.end();
        return;
      }
    }

    if (req.method === 'PATCH' && url.pathname.startsWith('/upload/drive/v3/files/')) {
      const id = decodeURIComponent(url.pathname.split('/').pop());
      const f = store.get(id);
      if (!f) {
        res.writeHead(404);
        res.end();
        return;
      }
      clockMs += 1000;
      f.content = bodyBuf;
      f.modifiedTime = new Date(clockMs).toISOString();
      res.writeHead(200, { 'Content-Type': 'application/json', Date: dateHdr });
      res.end(JSON.stringify(metadataOf(f)));
      return;
    }

    res.writeHead(404);
    res.end();
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();
  const base = `http://127.0.0.1:${port}`;
  const ep = {
    apiBase: `${base}/drive/v3`,
    uploadBase: `${base}/upload/drive/v3`,
    authUrl: `${base}/oauth/auth`,
    tokenUrl: `${base}/oauth/token`,
    revokeUrl: `${base}/oauth/revoke`,
  };

  try {
    // 1. Scope guard checks
    assert.notEqual(validateAuthUrlScope('https://accounts.google.com/o/oauth2/v2/auth?scope=https://www.googleapis.com/auth/drive'), '');
    assert.notEqual(validateAuthUrlScope('https://accounts.google.com/o/oauth2/v2/auth?scope=https://www.googleapis.com/auth/drive.appdata&scope=email'), '');
    assert.equal(validateAuthUrlScope(buildAuthorizationUrl(ep.authUrl, 'cid', 'http://127.0.0.1:1234/', 'ch', 'st')), '');
    assert.equal(validateTokenScope(DRIVE_APPDATA_SCOPE), true);
    assert.equal(validateTokenScope(`${DRIVE_APPDATA_SCOPE} email`), false);

    // 2. Seed device record (live) + resource record (expired by Drive Date despite future writtenAt, no access)
    const devId = 'dev0000000000000000001';
    const resId = 'res0000000000000000001';
    store.set('d1', {
      id: 'd1',
      name: `fmsx-device-${devId}.json`,
      mimeType: 'application/json',
      parents: ['appDataFolder'],
      createdTime: '2026-12-13T11:58:00Z',
      modifiedTime: '2026-12-13T11:58:00Z',
      content: Buffer.from(JSON.stringify({
        schemaVersion: 1,
        type: 'device',
        writtenAt: '2020-01-01T00:00:00Z',
        ttlSeconds: 300,
        record: { deviceId: devId, deviceName: 'MARK', presence: 'online', capabilities: ['e2e-v1', 'command-v1'], e2eKey: 'AAAA' },
      })),
    });
    store.set('r1', {
      id: 'r1',
      name: `fmsx-resource-${resId}.json`,
      mimeType: 'application/json',
      parents: ['appDataFolder'],
      createdTime: '2026-12-13T11:40:00Z',
      modifiedTime: '2026-12-13T11:40:00Z',
      content: Buffer.from(JSON.stringify({
        schemaVersion: 1,
        type: 'resource',
        writtenAt: '2026-12-13T11:59:55Z',
        ttlSeconds: 300,
        record: { resourceId: resId, name: 'Photos', presence: 'online' },
      })),
    });

    const token = await ensureAccessToken({ clientId: 'cid', clientSecret: 'csec', refreshToken: 'mock-refresh' }, ep);
    assert.equal(token, 'mock-access');

    // 3. Quota + write-clipboard + corrupt-payload + write-request + write-command + mutate-unknown + inspect
    const labDeviceIds = new Set([devId]);
    const clip = await runWriteClipboard(ep, token, { text: 'hello drive\n' });
    const reqPkt = await runWriteRequest(ep, token, { 'resource-id': resId, 'request-action': 'list', 'target-id': devId });
    const cmdClear = await runWriteCommand(ep, token, { mode: 'clear', 'target-id': devId });
    const cmdMoved = await runWriteCommand(ep, token, { mode: 'moved', 'source-packet-id': cmdClear.packetId }, labDeviceIds);
    const unk = await runMutateUnknown(ep, token, { 'target-id': devId }, labDeviceIds);
    const otherDevice = newId22();
    const queueRoot = (await ensureQueueFolder(ep, token)).folder;
    const makeDevicePacket = async (senderDeviceId) => {
      const id = newId22();
      const folder = await createFolder(ep, token, queueRoot.id, id);
      const manifest = { packetId: id, senderDeviceId, targetDeviceId: devId, payloadKind: 'FILES' };
      await uploadSmallFile(ep, token, folder.id, 'sample.txt', 'text/plain', Buffer.from('mock payload'));
      await uploadSmallFile(ep, token, folder.id, 'manifest.json', 'application/json', Buffer.from(JSON.stringify(manifest)));
      return id;
    };
    const labPacket = await makeDevicePacket(devId);
    const personalPacket = await makeDevicePacket(otherDevice);
    const uncommitted = await createFolder(ep, token, queueRoot.id, newId22());
    const interruptedProbe = await createFolder(ep, token, queueRoot.id, newId22(), PROBE_PACKET);
    assert.throws(() => requireLabTarget(otherDevice, labDeviceIds), /explicit target ID/);
    assert.throws(() => requireLabTarget('', labDeviceIds), /explicit target ID/);
    await assert.rejects(runCorruptPayload(ep, token, personalPacket, 'sample.txt', labDeviceIds), /lab-owned/);
    await assert.rejects(runCorruptPayload(ep, token, clip.packetId, 'clipboard.txt', labDeviceIds), /non-clipboard/);
    const corrupted = await runCorruptPayload(ep, token, labPacket, 'sample.txt', labDeviceIds);
    assert.notEqual(corrupted.sha256Before, corrupted.sha256After);

    await assert.rejects(runFillQuota(ep, token, 1024, '', 'disposable@example.test'), /requires -SeparateAccount/);
    await assert.rejects(runFillQuota(ep, token, 1024, 'wrong@example.test', 'wrong@example.test'), /not signed in/);
    assert.equal((await runInspect(ep, token)).fillers.length, 0);
    const fill = await runFillQuota(ep, token, 1024, 'Disposable@example.test', 'disposable@example.test');
    const inspected = await runInspect(ep, token);
    const devRec = inspected.records.find((r) => r.recordId === devId);
    const resRec = inspected.records.find((r) => r.recordId === resId);
    assert.equal(devRec.state, 'live', 'device record live on Drive clock despite old writtenAt');
    assert.equal(resRec.state, 'expired', 'resource record expired on Drive clock despite future writtenAt');
    assert.equal(resRec.hasAccess, false, 'resource record carries no access');
    assert.equal(devRec.presence, 'online', 'device record exposes presence');
    assert.equal(resRec.presence, 'online', 'resource record exposes presence');
    assert.equal(inspected.queue.find((p) => p.folderName === clip.packetId).manifestAfterPayloads, true);
    assert.equal(inspected.queue.find((p) => p.folderName === reqPkt.packetId).manifest.hasRequest, true);
    assert.equal(inspected.queue.find((p) => p.folderName === cmdMoved.packetId).manifest.hasCommand, true);
    assert.equal(inspected.queue.find((p) => p.folderName === unk.packetId).manifest.payloadKind, 'LAB_UNKNOWN_KIND');
    assert.equal(inspected.fillers.length, 1);

    const qUrl = `${ep.apiBase}/about?fields=${encodeURIComponent('storageQuota(limit,usage)')}`;
    const qRes = await driveJson(qUrl, token);
    assert.equal(Number(qRes.data.storageQuota.limit), quotaLimit);

    // 4. Clean queue + fillers
    const cleaned = await runCleanQueue(ep, token, true, labDeviceIds);
    assert.equal(cleaned.queueState, 'no lab packets');
    assert.equal(cleaned.deletedPackets, 7);
    assert.equal(cleaned.deletedFillers, 1);
    assert.deepEqual(cleaned.preservedPackets.map((p) => p.packetId).sort(), [personalPacket, uncommitted.name].sort());
    const afterClean = await runInspect(ep, token);
    assert.deepEqual(afterClean.queue.map((p) => p.folderName).sort(), [personalPacket, uncommitted.name].sort());
    assert(!store.has(interruptedProbe.id));
    assert.equal(afterClean.fillers.length, 0);

    // Unused issuedCodes map sanity
    issuedCodes.set('noop', { scope: DRIVE_APPDATA_SCOPE });
    issuedCodes.delete('noop');

    return {
      ok: true,
      packetsTested: 9,
      preservedPackets: cleaned.preservedPackets.length,
      quotaGuard: 'passed',
      targetGuard: 'passed',
      fillBytes: fill.bytes,
      corruptedShaChanged: true,
      clockCheck: 'passed',
    };
  } finally {
    server.close();
  }
}

async function main() {
  const { cmd, opts } = parseArgs(process.argv.slice(2));
  if (cmd === 'self-test') {
    const res = await runSelfTest();
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }

  const ep = endpointsFromOpts(opts);
  const secrets = await readStdinJson();
  const labDeviceIds = new Set(Array.isArray(secrets.labDeviceIds)
    ? secrets.labDeviceIds.filter((id) => typeof id === 'string' && /^[A-Za-z0-9_-]{22}$/.test(id))
    : []);

  if (cmd === 'fill-quota') requireSeparateAccount(secrets.separateAccount, secrets.quotaTestAccount);
  if (cmd === 'write-clipboard') {
    throw new Error('WriteClipboard is offline-only because Drive clipboard is shared across the account');
  }
  if (['write-request', 'write-reply', 'write-command'].includes(cmd) ||
      (cmd === 'mutate-unknown' && !opts['packet-id'] && !opts['file-id'])) {
    requireLabTarget(opts['target-id'], labDeviceIds);
  }
  if (cmd === 'clean-queue' && labDeviceIds.size === 0) {
    throw new Error('configure the lab nodes\' Drive device IDs before cleaning the queue');
  }

  if (cmd === 'auth-signin') {
    const res = await runSignIn(ep, secrets, opts);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'auth-refresh') {
    const token = await ensureAccessToken({ ...secrets, accessToken: '' }, ep);
    process.stdout.write(`${JSON.stringify({ ok: true, accessToken: token })}\n`);
    return;
  }
  if (cmd === 'auth-revoke') {
    if (secrets.ownerPresent !== true) throw new Error('Drive revocation requires the owner present');
    if (!secrets.refreshToken) {
      process.stdout.write(`${JSON.stringify({ ok: true, revoked: false })}\n`);
      return;
    }
    const res = await postForm(ep.revokeUrl, { token: secrets.refreshToken });
    process.stdout.write(`${JSON.stringify({ ok: true, revoked: res.ok || res.status === 400 })}\n`);
    return;
  }

  const token = await ensureAccessToken(secrets, ep);

  if (cmd === 'quota') {
    const url = `${ep.apiBase}/about?fields=${encodeURIComponent('storageQuota(limit,usage)')}`;
    const res = await driveJson(url, token);
    const limitBytes = Number(res.data?.storageQuota?.limit || 0);
    const usageBytes = Number(res.data?.storageQuota?.usage || 0);
    const freeBytes = limitBytes > 0 ? Math.max(0, limitBytes - usageBytes) : null;
    process.stdout.write(`${JSON.stringify({ ok: true, driveDate: res.driveDate, limitBytes, usageBytes, freeBytes })}\n`);
    return;
  }
  if (cmd === 'inspect') {
    const res = await runInspect(ep, token);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'clean-queue') {
    const res = await runCleanQueue(ep, token, Boolean(opts['include-fillers']), labDeviceIds);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'delete') {
    if (!opts['file-id'] && !opts['packet-id']) throw new Error('--file-id or --packet-id is required for delete');
    const state = await runInspect(ep, token);
    const packets = state.queue.filter((p) => opts['file-id']
      ? p.folderId === opts['file-id']
      : p.folderName === opts['packet-id']);
    if (packets.length !== 1 || !isLabPacket(packets[0], labDeviceIds)) {
      throw new Error('delete requires one lab-owned packet folder');
    }
    const pkt = packets[0];
    await deleteDriveFile(ep, token, pkt.folderId);
    process.stdout.write(`${JSON.stringify({ ok: true, deletedPacketId: pkt.folderName, deletedFolderId: pkt.folderId })}\n`);
    return;
  }
  if (cmd === 'corrupt-payload') {
    if (!opts['packet-id']) throw new Error('--packet-id is required for corrupt-payload');
    const res = await runCorruptPayload(ep, token, String(opts['packet-id']), opts['file-name'] ? String(opts['file-name']) : '', labDeviceIds);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'write-request') {
    const res = await runWriteRequest(ep, token, opts);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'write-reply') {
    const res = await runWriteReply(ep, token, opts);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'write-command') {
    const res = await runWriteCommand(ep, token, opts, labDeviceIds);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'mutate-unknown') {
    const res = await runMutateUnknown(ep, token, opts, labDeviceIds);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'fill-quota') {
    const res = await runFillQuota(ep, token, opts.bytes, secrets.separateAccount, secrets.quotaTestAccount);
    process.stdout.write(`${JSON.stringify(res)}\n`);
    return;
  }
  if (cmd === 'clear-fill') {
    const state = await runInspect(ep, token);
    let deleted = 0;
    for (const f of state.fillers) {
      await deleteDriveFile(ep, token, f.fileId);
      deleted += 1;
    }
    process.stdout.write(`${JSON.stringify({ ok: true, deletedFillers: deleted })}\n`);
    return;
  }

  throw new Error(`unknown command: ${cmd}`);
}

main().catch((err) => {
  const code = Number(err?.exitCode || 1);
  process.stderr.write(`${err?.message || String(err)}\n`);
  process.exit(code);
});

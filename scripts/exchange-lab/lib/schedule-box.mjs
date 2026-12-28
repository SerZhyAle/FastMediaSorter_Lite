// Sends one sealed DEVICE-EXCHANGE schedule-request as the lab agent and prints schedule-result answers as one JSON line.
// Started by Test-LabScheduleReplay.ps1 with LOCALAPPDATA pointing at the lab agent's vault; never mutates trust storage.
//
// Modes:
//   self-test <clientDir>
//     Offline verification of fixed requestId sealing/opening, pre-restart cached replay, missing-operation refusal,
//     post-restart empty-ring reply and moved-requestId rejection using real FMS_Web E2E modules and an in-memory target.
//
//   <clientDir> <askJson>
//     Live mode. askJson fields:
//       target     deviceId of the target (required unless replay is set)
//       payload    clear JSON object to seal (e.g. { v: 1, verb: 'delete', operationId: '...' })
//       requestId  optional caller-chosen requestId (non-empty string, no whitespace); random if omitted
//       form       plain (default) | moved | other-key | other-from
//       times      number of times to post the identical envelope (default 1)
//       save       optional path to write the sealed envelope JSON (no keys, no tokens, no plaintext)
//       replay     optional path to load a saved envelope JSON and post it unmodified
//       waitMs     timeout waiting for answers (default 20000)
//       trailMs    trailing wait after answers arrive to catch unexpected duplicates (default 1000)
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

// Invoke-LabAgentCall appends '--json' to CLI calls; ignore it here since output is always one JSON line.
const posArgs = process.argv.slice(2).filter((arg) => arg !== '--json');
const isSelfTest = posArgs[0] === 'self-test';
const clientDir = isSelfTest ? posArgs[1] : posArgs[0];

const finish = (answer, exit) => {
  console.log(JSON.stringify(answer));
  process.exit(exit);
};

if (!clientDir) {
  finish({ ok: false, reason: 'missing-client-dir' }, 2);
}

const load = (...parts) => import(pathToFileURL(join(clientDir, ...parts)).href);

const {
  createAccountStream,
  scheduleRequestEnvelope,
  scheduleResultEnvelope,
  helloEnvelope,
  keepaliveProposal,
} = await load('..', 'web', 'data', 'account-stream.js');
const { fromBase64Url, toBase64Url } = await load('..', 'web', 'data', 'e2e', 'bytes.js');
const { boxContext, openBox, sealBox, OpenFailure } = await load('..', 'web', 'data', 'e2e', 'sealed-box.js');
const { createDirectorySession } = await load('..', 'web', 'app', 'directory.js');
const { createOsVault, generateAgentKeyPair, importAgentPrivateKey } = await load('key-vault.js');
const { createTlsSocketClass } = await load('tls-websocket.js');
const { agentProductVersion } = await load('client.js');

const randomId = () => toBase64Url(crypto.getRandomValues(new Uint8Array(16)));

function equalBytes(a, b) {
  if (!a || !b || a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i += 1) diff |= a[i] ^ b[i];
  return diff === 0;
}

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

async function runSelfTest() {
  const controllerPair = await generateAgentKeyPair();
  const targetPair = await generateAgentKeyPair();
  const controller = Object.freeze({
    deviceId: 'lab-controller-dev',
    privateKey: controllerPair.privateKey,
    publicKey: controllerPair.publicKey,
  });
  const target = Object.freeze({
    deviceId: 'lab-target-dev',
    privateKey: targetPair.privateKey,
    publicKey: targetPair.publicKey,
  });

  const ops = new Map([
    ['op-old', { id: 'op-old', name: 'Old lab op' }],
    ['op-keep', { id: 'op-keep', name: 'Keep lab op' }],
  ]);
  const ring = new Map();
  let consentCount = 0;

  async function mockReceive(envelope) {
    const opened = await openBox({
      box: envelope.box,
      context: boxContext.schedule(envelope.requestId),
      self: target,
      trusts: (from, key) => from === controller.deviceId && equalBytes(key, controller.publicKey),
    });
    if (!opened.ok) return { dropped: true, openReason: opened.reason };

    const ringKey = `${opened.from}\0${envelope.requestId}`;
    if (ring.has(ringKey)) {
      return {
        dropped: false,
        envelope: scheduleResultEnvelope({
          toDeviceId: opened.from,
          requestId: envelope.requestId,
          box: ring.get(ringKey),
        }),
      };
    }

    const req = opened.payload;
    let answer;
    if (req.verb === 'delete') {
      if (ops.has(req.operationId)) {
        consentCount += 1;
        ops.delete(req.operationId);
        answer = { v: 1, outcome: 'ok' };
      } else {
        answer = { v: 1, outcome: 'refused', reason: 'not-found', member: 'operationId' };
      }
    } else {
      answer = { v: 1, outcome: 'refused', reason: 'unsupported' };
    }

    const { box } = await sealBox({
      payload: answer,
      context: boxContext.scheduleResult(envelope.requestId),
      sender: target,
      recipients: [{ deviceId: opened.from, publicKey: opened.fromKey }],
    });
    ring.set(ringKey, box);
    return {
      dropped: false,
      envelope: scheduleResultEnvelope({
        toDeviceId: opened.from,
        requestId: envelope.requestId,
        box,
      }),
    };
  }

  async function openResult(resultEnv) {
    const opened = await openBox({
      box: resultEnv.box,
      context: boxContext.scheduleResult(resultEnv.requestId),
      self: controller,
      trusts: (from, key) => from === target.deviceId && equalBytes(key, target.publicKey),
    });
    assert(opened.ok, `failed to open schedule-result: ${opened.reason}`);
    return opened.payload;
  }

  const fixedRequestId = 'lab-fixed-req-001';
  const tempDir = await mkdtemp(join(tmpdir(), 'fms-schedule-box-'));
  const savedPath = join(tempDir, 'saved-envelope.json');
  try {
    // 1. Fixed requestId delete saved to disk.
    const { box: box1 } = await sealBox({
      payload: { v: 1, verb: 'delete', operationId: 'op-old' },
      context: boxContext.schedule(fixedRequestId),
      sender: controller,
      recipients: [target],
    });
    const env1 = scheduleRequestEnvelope({ toDeviceId: target.deviceId, requestId: fixedRequestId, box: box1 });
    assert(env1.requestId === fixedRequestId, 'envelope requestId mismatch');
    await writeFile(savedPath, JSON.stringify(env1), 'utf8');

    const res1 = await mockReceive(env1);
    assert(!res1.dropped, 'case 1 unexpectedly dropped');
    const ans1 = await openResult(res1.envelope);
    assert(ans1.outcome === 'ok', `case 1 expected ok, got ${ans1.outcome}`);
    assert(consentCount === 1, `case 1 expected consentCount 1, got ${consentCount}`);
    assert(!ops.has('op-old') && ops.has('op-keep'), 'case 1 op state mismatch');

    // 2. Pre-restart replay of saved envelope verbatim returns cached ok.
    const replayedPre = JSON.parse(await readFile(savedPath, 'utf8'));
    assert(replayedPre.requestId === fixedRequestId, 'case 2 saved requestId mismatch');
    const res2 = await mockReceive(replayedPre);
    assert(!res2.dropped, 'case 2 unexpectedly dropped');
    const ans2 = await openResult(res2.envelope);
    assert(ans2.outcome === 'ok', `case 2 expected cached ok, got ${ans2.outcome}`);
    assert(consentCount === 1, `case 2 expected consentCount 1, got ${consentCount}`);
    assert(ops.has('op-keep'), 'case 2 op-keep removed');

    // 3. Missing operation delete with fresh requestId returns not-found without extra consent.
    const missingReqId = randomId();
    const { box: box3 } = await sealBox({
      payload: { v: 1, verb: 'delete', operationId: 'op-missing' },
      context: boxContext.schedule(missingReqId),
      sender: controller,
      recipients: [target],
    });
    const env3 = scheduleRequestEnvelope({ toDeviceId: target.deviceId, requestId: missingReqId, box: box3 });
    const res3 = await mockReceive(env3);
    assert(!res3.dropped, 'case 3 unexpectedly dropped');
    const ans3 = await openResult(res3.envelope);
    assert(
      ans3.outcome === 'refused' && ans3.reason === 'not-found' && ans3.member === 'operationId',
      `case 3 unexpected answer: ${JSON.stringify(ans3)}`,
    );
    assert(consentCount === 1, `case 3 expected consentCount 1, got ${consentCount}`);

    // 4. Post-restart empty replay ring treats replayed envelope as new -> truthful not-found.
    ring.clear();
    const replayedPost = JSON.parse(await readFile(savedPath, 'utf8'));
    const res4 = await mockReceive(replayedPost);
    assert(!res4.dropped, 'case 4 unexpectedly dropped');
    const ans4 = await openResult(res4.envelope);
    assert(
      ans4.outcome === 'refused' && ans4.reason === 'not-found' && ans4.member === 'operationId',
      `case 4 unexpected answer: ${JSON.stringify(ans4)}`,
    );
    assert(consentCount === 1, `case 4 expected consentCount 1, got ${consentCount}`);
    assert(ops.has('op-keep'), 'case 4 op-keep removed');

    // 5. Moved envelope (outer requestId differs from sealed context) is rejected with BAD_TAG.
    const sealedFor = randomId();
    const movedReqId = randomId();
    const { box: box5 } = await sealBox({
      payload: { v: 1, verb: 'delete', operationId: 'op-keep' },
      context: boxContext.schedule(sealedFor),
      sender: controller,
      recipients: [target],
    });
    const env5 = scheduleRequestEnvelope({ toDeviceId: target.deviceId, requestId: movedReqId, box: box5 });
    const res5 = await mockReceive(env5);
    assert(res5.dropped && res5.openReason === OpenFailure.BAD_TAG, `case 5 expected BAD_TAG drop, got ${JSON.stringify(res5)}`);
    assert(ops.has('op-keep'), 'case 5 op-keep removed');

    finish({
      ok: true,
      checks: 5,
      fixedRequestId,
      preRestartCached: true,
      missingOpRefused: true,
      postRestartRingEmpty: true,
      movedRejected: true,
    }, 0);
  } finally {
    await rm(tempDir, { recursive: true, force: true });
  }
}

if (isSelfTest) {
  try {
    await runSelfTest();
  } catch (error) {
    finish({ ok: false, error: error instanceof Error ? error.message : String(error) }, 1);
  }
}

const rawAsk = posArgs[1];
if (!rawAsk) {
  finish({ ok: false, reason: 'missing-ask-json' }, 2);
}

let ask;
try {
  ask = JSON.parse(rawAsk);
} catch (error) {
  finish({ ok: false, reason: 'invalid-ask-json', detail: error instanceof Error ? error.message : String(error) }, 2);
}

const form = ask.form ?? 'plain';
if (!['plain', 'moved', 'other-key', 'other-from'].includes(form)) {
  finish({ ok: false, reason: 'invalid-form' }, 2);
}
const times = Number.isInteger(ask.times) && ask.times >= 1 ? ask.times : 1;
const waitMs = Number.isFinite(ask.waitMs) && ask.waitMs > 0 ? ask.waitMs : 20000;
const trailMs = Number.isFinite(ask.trailMs) && ask.trailMs >= 0 ? ask.trailMs : 1000;

if (!ask.replay) {
  if (!ask.target || typeof ask.target !== 'string') {
    finish({ ok: false, reason: 'missing-target' }, 2);
  }
  if (!ask.payload || typeof ask.payload !== 'object' || Array.isArray(ask.payload)) {
    finish({ ok: false, reason: 'missing-payload' }, 2);
  }
  if (ask.requestId !== undefined && ask.requestId !== '') {
    if (typeof ask.requestId !== 'string' || !ask.requestId.trim() || /\s/.test(ask.requestId)) {
      finish({ ok: false, reason: 'invalid-request-id' }, 2);
    }
  }
}

const record = await createOsVault().load();
if (!record) finish({ ok: false, reason: 'not-enrolled' }, 2);
const self = Object.freeze({
  deviceId: record.deviceId,
  privateKey: await importAgentPrivateKey(record.privateKeyJwk),
  publicKey: fromBase64Url(record.publicKeyB64),
});

const answers = [];
let directory = null;
let expected = new Set();
const stream = createAccountStream({
  url: `wss://${record.host}/v2/ws`,
  Socket: createTlsSocketClass({ expectedFp: record.fp || '' }),
  onMessage: (message) => {
    directory?.message(message);
    if (message?.type === 'schedule-result' && expected.has(message.requestId)) {
      answers.push({ at: Date.now(), message });
    }
  },
});

const opened = await stream.open(helloEnvelope({
  deviceId: record.deviceId,
  deviceToken: record.deviceToken,
  productVersion: agentProductVersion,
  keepaliveSeconds: keepaliveProposal,
}));
if (opened.kind !== 'welcome') finish({ ok: false, reason: opened.reason ?? opened.kind }, 2);

const control = Object.freeze({
  request: (message, answer) => stream.request(message, answer),
  post: (message) => stream.post(message),
  self: () => self,
  welcome: () => opened.welcome,
  accountKind: () => opened.welcome.accountKind,
});

// Read-only trust map so lab runs never mutate the agent vault.
directory = createDirectorySession({
  control,
  store: {
    loadTrust: () => new Map(Object.entries(record.trust ?? {}).filter(([, key]) => typeof key === 'string')),
    saveTrust() {},
  },
});
await directory.online();

let envelope;
let sealedFor;
if (ask.replay) {
  envelope = JSON.parse(await readFile(ask.replay, 'utf8'));
  sealedFor = envelope.requestId;
} else {
  const recipient = directory.recipientOf(ask.target);
  if (!recipient) {
    directory.offline();
    stream.close({ bye: true });
    finish({ ok: false, reason: 'target-unavailable' }, 2);
  }
  let sender = self;
  if (form === 'other-key') {
    const pair = await generateAgentKeyPair();
    sender = { deviceId: self.deviceId, privateKey: await importAgentPrivateKey(pair.privateKeyJwk), publicKey: pair.publicKey };
  } else if (form === 'other-from') {
    sender = { ...self, deviceId: randomId() };
  }
  sealedFor = ask.requestId ? ask.requestId : randomId();
  const { box } = await sealBox({
    payload: ask.payload,
    context: boxContext.schedule(sealedFor),
    sender,
    recipients: [recipient],
  });
  envelope = scheduleRequestEnvelope({
    toDeviceId: ask.target,
    requestId: form === 'moved' ? randomId() : sealedFor,
    box,
  });
}

if (ask.save) {
  await writeFile(ask.save, JSON.stringify(envelope), 'utf8');
}

expected = new Set([envelope.requestId, sealedFor]);
const sentAt = Date.now();
for (let i = 0; i < times; i += 1) {
  if (!stream.post(envelope)) {
    directory.offline();
    stream.close({ bye: true });
    finish({ ok: false, reason: 'stream-ended' }, 2);
  }
}

const until = sentAt + waitMs;
while (Date.now() < until && answers.length < times) {
  await new Promise((next) => setTimeout(next, 50));
}
if (trailMs > 0) {
  await new Promise((next) => setTimeout(next, trailMs));
}

const said = [];
for (const { at, message } of answers) {
  const one = { requestId: message.requestId, ms: at - sentAt, clearReason: message.reason ?? null };
  if (message.box) {
    const open = await openBox({
      box: message.box,
      context: boxContext.scheduleResult(message.requestId),
      self,
      trusts: (from, key) => directory.trusts(from, key),
    });
    if (open.ok) {
      one.opened = true;
      one.payload = open.payload;
    } else {
      one.opened = false;
      one.notOpened = open.reason;
    }
  }
  said.push(one);
}

directory.offline();
stream.close({ bye: true });
setTimeout(() => {
  finish({
    ok: true,
    accountKind: opened.welcome.accountKind,
    target: envelope.toDeviceId,
    requestId: envelope.requestId,
    sealedFor,
    times,
    answers: said,
  }, 0);
}, 200);

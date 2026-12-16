// Sends one hand-made REMOTE-CONTROL request as the lab agent and prints what came back, as one JSON line.
// Started by Test-LabReplay.ps1 with LOCALAPPDATA on the lab agent's vault; it is never run by hand.
//
// It uses the modules of the FMS_Web agent client (the folder in argv[2]) and only the lab agent's own identity. The
// file it can keep (`save`) holds one sealed envelope: no key, no token, no open text.
//
// argv[3] is JSON:
//   target        device id of the target
//   verb, args    the command
//   ttlSeconds    default 120
//   shiftSeconds  added to the clock when issuedAt is written: -320 is a request of the past, 301 one of the future
//   form          plain      sealed and posted as it should be
//                 moved      posted under another requestId than the one it was sealed for
//                 other-key  sealed with a key pair the target has never seen, under the agent's own device id
//                 other-from sealed by the agent's key with another device id written in the box
//                 blind      sealed for a key made up here: for a controller that is not shown the target at all (a guest)
//   times         how many times the same envelope is posted, default 1
//   save / replay file to keep the envelope in / file to post again (then verb, args and form are not used)
//   waitMs        how long to collect answers, default 8000
import { readFile, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const clientDir = process.argv[2];
const ask = JSON.parse(process.argv[3]);
const load = (...parts) => import(pathToFileURL(join(clientDir, ...parts)).href);

const { createAccountStream, commandRequestEnvelope, helloEnvelope, keepaliveProposal } = await load('..', 'web', 'data', 'account-stream.js');
const { fromBase64Url, toBase64Url } = await load('..', 'web', 'data', 'e2e', 'bytes.js');
const { boxContext, openBox, sealBox } = await load('..', 'web', 'data', 'e2e', 'sealed-box.js');
const { createDirectorySession } = await load('..', 'web', 'app', 'directory.js');
const { createOsVault, generateAgentKeyPair, importAgentPrivateKey } = await load('key-vault.js');
const { createTlsSocketClass } = await load('tls-websocket.js');
const { agentProductVersion } = await load('client.js');

const randomId = () => toBase64Url(crypto.getRandomValues(new Uint8Array(16)));
const finish = (answer, exit) => { console.log(JSON.stringify(answer)); process.exit(exit); };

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
    if (message?.type === 'command-result' && expected.has(message.requestId)) answers.push({ at: Date.now(), message });
  },
});
const opened = await stream.open(helloEnvelope({
  deviceId: record.deviceId, deviceToken: record.deviceToken, productVersion: agentProductVersion, keepaliveSeconds: keepaliveProposal,
}));
if (opened.kind !== 'welcome') finish({ ok: false, reason: opened.reason ?? opened.kind }, 2);

const control = Object.freeze({
  request: (message, answer) => stream.request(message, answer),
  post: (message) => stream.post(message),
  self: () => self,
  welcome: () => opened.welcome,
  accountKind: () => opened.welcome.accountKind,
});
// The trust the agent already holds is read and never written back: a lab run changes nothing in its vault.
directory = createDirectorySession({
  control,
  store: { loadTrust: () => new Map(Object.entries(record.trust ?? {}).filter(([, key]) => typeof key === 'string')), saveTrust() {} },
});
await directory.online();

let envelope;
let sealedFor;
if (ask.replay) {
  envelope = JSON.parse(await readFile(ask.replay, 'utf8'));
  sealedFor = envelope.requestId;
} else {
  const recipient = ask.form === 'blind'
    ? { deviceId: ask.target, publicKey: (await generateAgentKeyPair()).publicKey }
    : directory.recipientOf(ask.target);
  if (!recipient) finish({ ok: false, reason: 'target-unavailable' }, 2);
  let sender = self;
  if (ask.form === 'other-key') {
    const pair = await generateAgentKeyPair();
    sender = { deviceId: self.deviceId, privateKey: await importAgentPrivateKey(pair.privateKeyJwk), publicKey: pair.publicKey };
  } else if (ask.form === 'other-from') {
    sender = { ...self, deviceId: randomId() };
  }
  sealedFor = randomId();
  const issuedAt = new Date(Date.now() + (ask.shiftSeconds ?? 0) * 1000).toISOString().replace(/\.\d{3}Z$/, 'Z');
  const { box } = await sealBox({
    payload: { v: 1, verb: ask.verb, args: ask.args ?? {}, issuedAt, ttlSeconds: ask.ttlSeconds ?? 120 },
    context: boxContext.command(sealedFor),
    sender,
    recipients: [recipient],
  });
  envelope = commandRequestEnvelope({ toDeviceId: ask.target, requestId: ask.form === 'moved' ? randomId() : sealedFor, box });
}
if (ask.save) await writeFile(ask.save, JSON.stringify(envelope));

expected = new Set([envelope.requestId, sealedFor]);
const sentAt = Date.now();
for (let i = 0; i < (ask.times ?? 1); i += 1) {
  if (!stream.post(envelope)) finish({ ok: false, reason: 'stream-ended' }, 2);
}
// All answers are waited for, and then one second more: an answer too many is a finding as well.
const until = sentAt + (ask.waitMs ?? 8000);
while (Date.now() < until && answers.length < (ask.times ?? 1)) await new Promise((next) => setTimeout(next, 50));
await new Promise((next) => setTimeout(next, 1000));

const said = [];
for (const { at, message } of answers) {
  const one = { requestId: message.requestId, ms: at - sentAt, clearReason: message.reason ?? null };
  if (message.box) {
    const open = await openBox({
      box: message.box, context: boxContext.commandResult(message.requestId), self, trusts: (from, key) => directory.trusts(from, key),
    });
    if (open.ok) Object.assign(one, { status: open.payload.status, exit: open.payload.exit, reason: open.payload.reason ?? null, data: open.payload.data ?? null });
    else one.notOpened = open.reason;
  }
  said.push(one);
}
directory.offline();
stream.close({ bye: true });
setTimeout(() => finish({ ok: true, accountKind: opened.welcome.accountKind, requestId: envelope.requestId, sealedFor, times: ask.times ?? 1, answers: said }, 0), 200);

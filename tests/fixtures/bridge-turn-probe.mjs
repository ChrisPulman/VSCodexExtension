import fs from 'node:fs';
import vm from 'node:vm';
import readline from 'node:readline';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { EventEmitter } from 'node:events';
import { PassThrough, Writable } from 'node:stream';

const source = fs.readFileSync(process.argv[2], 'utf8').replace(/^\uFEFF?#![^\n]*\n/, '').replace(/^import .*;\r?\n/gm, '');
const sent = [];
const emitted = [];
const screenshotPath = 'C:/Screenshots/clipboard 日本語.png';
const images = [{ kind: 'image', path: screenshotPath }, { kind: 'file', path: 'notes.txt' }];
const extended = process.argv[3] === 'extended';
let spawned = 0;
let api;
let rejectReview = false;
let rejectLoginUrl = false;
const fakeSpawn = () => {
  spawned++;
  const child = new EventEmitter();
  child.stdout = new PassThrough();
  child.stderr = new PassThrough();
  child.exitCode = null;
  child.killed = false;
  child.kill = () => { child.killed = true; child.emit('close', 0); };
  const output = messages => child.stdout.write(messages.map(message => JSON.stringify(message)).join('\n') + '\n');
  child.stdin = new Writable({
    write(chunk, encoding, callback) {
      const request = JSON.parse(chunk.toString('utf8'));
      sent.push(request);
      if (request.method === 'initialize') output([{ id: request.id, result: {} }]);
      else if (request.method === 'thread/start') output([{ id: request.id, result: { thread: { id: 'thread-test' } } }]);
      else if (request.method === 'account/login/start') output([{ id: request.id, result: {
        type: 'chatgpt', loginId: 'pending-test',
        authUrl: rejectLoginUrl ? 'https://example.test/unexpected' : 'https://auth.openai.com/authorize?state=fixture'
      } }]);
      else if (request.method === 'account/login/cancel') output([{ id: request.id, result: { status: 'canceled' } }]);
      else if (request.method === 'review/start') {
        if (rejectReview) {
          output([{ id: request.id, error: { code: -32601, message: 'review/start unsupported' } }]);
        } else {
          const params = { threadId: 'thread-test', turnId: 'review-test' };
          output([
            { id: request.id, result: { turn: { id: params.turnId }, reviewThreadId: params.threadId } },
            { method: 'turn/plan/updated', params: { ...params, plan: [{ step: 'Read fixture diff', status: 'inProgress' }] } },
            { method: 'turn/plan/updated', params: { ...params, turnId: 'stale-turn', plan: [{ step: 'Stale plan', status: 'completed' }] } },
            { method: 'turn/diff/updated', params: { ...params, diff: '+fixture' } },
            { method: 'thread/tokenUsage/updated', params: { ...params, tokenUsage: { total: { inputTokens: 9, cachedInputTokens: 4, outputTokens: 3, totalTokens: 12 } } } },
            { method: 'item/completed', params: { ...params, item: { type: 'exitedReviewMode', review: 'Native review result ✓' } } },
            { method: 'turn/completed', params: { ...params, turn: { id: params.turnId, status: 'completed' } } }
          ]);
        }
      }
      else if (request.method === 'turn/start') {
        const response = { id: request.id, result: { turn: { id: 'turn-test' } } };
        if (request.params.collaborationMode?.mode === 'plan') {
          const params = { threadId: 'thread-test', turnId: 'turn-test' };
          output([
            response,
            { method: 'item/plan/delta', params: { ...params, delta: 'Draft plan' } },
            { method: 'item/completed', params: { ...params, item: { type: 'plan', text: 'Authoritative plan ✓' } } },
            { method: 'item/completed', params: { ...params, item: { type: 'agentMessage', text: 'Earlier commentary' } } },
            { method: 'turn/completed', params: { ...params, turn: { id: params.turnId, status: 'completed' } } }
          ]);
        } else if (request.params.input[0].text === 'elicitation') {
          output([response, { id: 0, method: 'mcpServer/elicitation/request', params: { threadId: 'thread-test', mode: 'form', requestedSchema: { type: 'object', properties: {} } } }]);
        } else if (request.params.input[0].text === 'failure') {
          output([response, { method: 'turn/completed', params: { threadId: 'thread-test', turn: { id: 'turn-test', status: 'failed', error: { message: 'simulated turn failure' } } } }]);
        } else {
          output([response, { method: 'item/agentMessage/delta', params: { threadId: 'thread-test', turnId: 'turn-test', delta: 'Überprüfung 日本語 😀' } }, { method: 'turn/completed', params: { threadId: 'thread-test', turn: { id: 'turn-test', status: 'completed' } } }]);
        }
      } else if (request.method === 'turn/steer') {
        output([{ id: request.id, result: { turnId: request.params.expectedTurnId } }]);
      } else if (request.id === 0 && request.result) {
        output([{ method: 'item/agentMessage/delta', params: { threadId: 'thread-test', turnId: 'turn-test', delta: 'Approved ✓' } }, { method: 'turn/completed', params: { threadId: 'thread-test', turn: { id: 'turn-test', status: 'completed' } } }]);
      }
      callback();
    }
  });
  return child;
};
const fakeProcess = {
  argv: [], env: { CODEX_CLI_PATH: 'mock-codex' }, platform: 'win32',
  stdin: new PassThrough(), once() {}, exit() {},
  stdout: { write(line) {
    const event = JSON.parse(line);
    emitted.push(event);
    if (event.type === 'approval-request') queueMicrotask(async () => {
      await api.handle({ command: 'steer', threadId: 'thread-test', prompt: 'Look at this screenshot', images });
      await api.handle({ command: 'respondServerRequest', requestId: event.requestId, result: { action: 'accept', content: {} } });
    });
  } }
};
const context = vm.createContext({
  readline, spawn: fakeSpawn, execFileSync() { throw new Error('Unexpected external execution'); },
  existsSync: value => value === 'mock-codex', readFileSync: fs.readFileSync, pathToFileURL, path,
  process: fakeProcess, console, setTimeout, clearTimeout, AbortController, queueMicrotask, URL
});
api = await vm.runInContext(`(async () => { ${source}\nreturn { handle, closeAppServer, processAppServerMessage }; })()`, context);
const deadline = setTimeout(() => { console.error('Bridge turn probe timed out'); process.exit(1); }, 5000);
try {
  if (extended) {
    const reviewTarget = { type: 'commit', sha: 'f00baa' };
    const review = await api.handle({ workspaceRoot: 'C:/workspace', reviewTarget });
    rejectReview = true;
    const failedReview = await api.handle({ workspaceRoot: 'C:/workspace', reviewTarget }).then(() => 'resolved', e => e.message);
    const plan = await api.handle({ workspaceRoot: 'C:/workspace', prompt: 'normal', model: 'gpt-5.4', reasoningEffort: 'high', planMode: true });
    const login = await api.handle({ command: 'startAccountLogin' });
    api.processAppServerMessage({ method: 'account/login/completed', params: { loginId: 'other-test', success: true, error: 'private detail' } });
    await api.handle({ command: 'cancelAccountLogin' });
    rejectLoginUrl = true;
    const badLogin = await api.handle({ command: 'startAccountLogin' }).then(() => 'resolved', e => e.message);
    rejectLoginUrl = false;
    await api.handle({ command: 'startAccountLogin' });
    api.processAppServerMessage({ method: 'account/login/completed', params: { loginId: 'pending-test', success: true, error: 'private detail' } });
    await api.handle({ command: 'cancelAccountLogin' });
    console.log(JSON.stringify({ review, failedReview, plan, login, badLogin, sent, emitted }));
  } else {
  const normal = await api.handle({ workspaceRoot: 'C:/workspace', prompt: 'normal', images });
  const elicitation = await api.handle({ workspaceRoot: 'C:/workspace', prompt: 'elicitation' });
  const failure = await api.handle({ workspaceRoot: 'C:/workspace', prompt: 'failure' }).then(() => 'resolved', error => error.message);
  console.log(JSON.stringify({ normal: normal.finalResponse, elicitation: elicitation.finalResponse, failure, methods: sent.filter(item => item.method).map(item => item.method), responseId: sent.find(item => item.id === 0)?.id, spawned, fallbackCount: emitted.filter(item => item.type === 'transport-fallback').length, startInput: sent.find(item => item.method === 'turn/start')?.params.input, steerInput: sent.find(item => item.method === 'turn/steer')?.params.input }));
  }
} finally {
  clearTimeout(deadline);
  api.closeAppServer();
}

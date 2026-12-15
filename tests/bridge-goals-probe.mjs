// Exercises the packaged adapter with an in-memory RPC peer; never launches Codex.
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
const source = readFileSync(process.argv[2], 'utf8');
const start = source.indexOf('async function manageThreadGoal(request)');
const end = source.indexOf('async function manageThread(request)', start);
const calls = [];
let failure = false;
let mismatch = false;
const context = vm.createContext({
  ensureAppServer: async () => ({ rpc: { send: async request => {
    calls.push(request);
    return failure ? { error: { message: 'unsupported' } } : { result: { goal: { threadId: mismatch ? 'other-thread' : request.params.threadId } } };
  } } }),
  nextAppServerId: () => calls.length,
  throwOnRpcError: response => { if (response.error) throw new Error(response.error.message); }
});
vm.runInContext(source.slice(start, end), context);
for (const action of ['status', 'set', 'pause', 'resume', 'clear']) {
  await context.manageThreadGoal({ action, threadId: 'exact-thread', origin: 'user', objective: 'Finish migration' });
}
const operations = calls.splice(0);
const rejected = [];
for (const request of [
  { action: 'set', origin: 'automatic', objective: 'bad' },
  { action: 'clear' },
  { action: 'set', origin: 'user', objective: 'x'.repeat(4001) },
  { action: 'status', threadId: '' }
]) {
  try { await context.manageThreadGoal({ threadId: 'exact-thread', ...request }); }
  catch { rejected.push(true); }
}
const invalidCalls = calls.splice(0).length;
mismatch = true;
let mismatchRejected = false;
try { await context.manageThreadGoal({ action: 'status', threadId: 'exact-thread' }); }
catch { mismatchRejected = true; }
calls.splice(0);
failure = true;
try { await context.manageThreadGoal({ action: 'clear', threadId: 'exact-thread', origin: 'user' }); } catch {}
process.stdout.write(JSON.stringify({ operations, rejected: rejected.length, invalidCalls, failedAttempts: calls.length, mismatchRejected }));

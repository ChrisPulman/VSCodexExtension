// Isolates packaged bridge controls with an in-memory RPC peer; never launches Codex.
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
const source = readFileSync(process.argv[2], 'utf8');
const start = source.indexOf('async function manageThreadControl(request)');
const end = source.indexOf('async function manageThread(request)', start);
const calls = [];
let unsupported = false;
const context = vm.createContext({
  ensureAppServer: async () => ({ rpc: { send: async request => {
    calls.push(request);
    return unsupported ? { error: { code: -32601, message: 'Method not found' } } : { result: {} };
  } } }),
  nextAppServerId: () => calls.length,
  throwOnRpcError: response => { if (response.error) throw new Error(response.error.message); }
});
vm.runInContext(source.slice(start, end), context);
for (const action of ['rename', 'compact']) await context.manageThreadControl({ action, threadId: 'captured-thread', name: '  Chosen title  ', origin: 'user' });
const operations = calls.splice(0);
let rejected = 0;
for (const change of [{ origin: 'automatic' }, { threadId: '' }, { action: 'delete' }, { name: '' }, { name: 'x'.repeat(121) }]) {
  try { await context.manageThreadControl({ action: 'rename', threadId: 'captured-thread', name: 'title', origin: 'user', ...change }); }
  catch { rejected++; }
}
const invalidCalls = calls.splice(0).length;
unsupported = true;
let failure = '';
try { await context.manageThreadControl({ action: 'compact', threadId: 'captured-thread', origin: 'user' }); }
catch (error) { failure = error.message; }
process.stdout.write(JSON.stringify({ operations, rejected, invalidCalls, failedAttempts: calls.length, failure }));

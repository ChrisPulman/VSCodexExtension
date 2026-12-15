import fs from 'node:fs';
import vm from 'node:vm';

const source = fs.readFileSync(process.argv[2], 'utf8');
const requests = [];
const replies = [
  { result: { account: { type: 'chatgpt', email: 'private', accessToken: 'secret' }, requiresOpenaiAuth: true } },
  { result: { account: null, requiresOpenaiAuth: false } },
  { error: { code: -1, message: 'mock failure' } }
];
const context = vm.createContext({
  ensureAppServer: async () => ({ rpc: { send: async request => { requests.push(request); return replies.shift(); } } }),
  nextAppServerId: () => requests.length + 1,
  throwOnRpcError: response => { if (response.error) throw new Error('mock failure'); }
});
vm.runInContext(source.slice(source.indexOf('async function getAccount()'), source.indexOf('async function getRateLimits()')), context);
const signedIn = await context.getAccount();
const provider = await context.getAccount();
const failure = await context.getAccount().then(() => false, () => true);
console.log(JSON.stringify({ requests, signedIn, provider, failure }));

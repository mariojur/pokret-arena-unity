// Runs MCP Unity tools from the command line while the Unity Editor is open.
// Usage (from the project folder): node Tools/mcp-call.cjs '[["get_play_mode_status",{}],["wait",5]]'
// A path to a JSON file works in place of the JSON text.
const { spawn } = require('child_process');
const fs = require('fs');

const arg = process.argv[2];
const steps = JSON.parse(arg.trim().startsWith('[') ? arg : fs.readFileSync(arg, 'utf8'));
const config = JSON.parse(fs.readFileSync('.mcp.json', 'utf8')).mcpServers['mcp-unity'];
const server = spawn(config.command, config.args, { stdio: ['pipe', 'pipe', 'ignore'] });
const waiting = new Map();
const sleep = seconds => new Promise(done => setTimeout(done, seconds * 1000));
let buffer = '', nextId = 0;

server.stdout.on('data', data => {
  buffer += data;
  const lines = buffer.split('\n');
  buffer = lines.pop();
  for (const line of lines) {
    let message;
    try { message = JSON.parse(line); } catch { continue; }
    waiting.get(message.id)?.(message);
    waiting.delete(message.id);
  }
});

const send = message => server.stdin.write(JSON.stringify({ jsonrpc: '2.0', ...message }) + '\n');
const request = (method, params) => new Promise(done => {
  const id = ++nextId;
  waiting.set(id, done);
  send({ id, method, params });
  setTimeout(() => done({ error: 'timed out' }), 30000);
});

(async () => {
  await request('initialize', { protocolVersion: '2024-11-05', capabilities: {}, clientInfo: { name: 'mcp-call', version: '1' } });
  send({ method: 'notifications/initialized' });
  await sleep(3); // The bridge connects to Unity in the background.
  for (const [name, args] of steps) {
    if (name === 'wait') { await sleep(args); continue; }
    const reply = await request('tools/call', { name, arguments: args });
    const text = reply.result?.content?.map(part => part.text).join('\n') ?? JSON.stringify(reply);
    console.log(`== ${name}${reply.result?.isError ? ' FAILED' : ''}\n${text}`);
  }
  server.kill();
})();

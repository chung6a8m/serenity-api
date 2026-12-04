import { readFile } from 'node:fs/promises';
import { createServer } from 'node:http';

let authority;
try {
  const url = new URL(process.env.SAPI_PROBE_AUTHORITY);
  if (url.protocol !== 'https:' || url.pathname !== '/' || url.username || url.password || url.search || url.hash) {
    throw new Error();
  }
  authority = url.origin;
} catch {
  console.error('SAPI_PROBE_AUTHORITY must be an HTTPS origin with a trusted certificate.');
  process.exit(2);
}

const origin = 'http://127.0.0.1:4173';
const files = new Map([
  ['/', ['index.html', 'text/html; charset=utf-8']],
  ['/callback', ['index.html', 'text/html; charset=utf-8']],
  ['/probe.js', ['dist/web-probe/src/probe.js', 'text/javascript']],
  ['/warehouse.js', ['dist/web-probe/src/warehouse.js', 'text/javascript']],
  ['/warehouse-draft.js', ['dist/web-probe/src/warehouse-draft.js', 'text/javascript']],
  ['/typescript-sdk/src/generated.js', ['dist/typescript-sdk/src/generated.js', 'text/javascript']],
  ['/typescript-sdk/src/refresh-session.js', ['dist/typescript-sdk/src/refresh-session.js', 'text/javascript']],
  ['/typescript-sdk/src/transport.js', ['dist/typescript-sdk/src/transport.js', 'text/javascript']],
  ['/oauth4webapi.js', ['node_modules/oauth4webapi/build/index.js', 'text/javascript']],
]);

const server = createServer(async (request, response) => {
  response.setHeader('Cache-Control', 'no-store');
  response.setHeader('Referrer-Policy', 'no-referrer');
  response.setHeader('X-Content-Type-Options', 'nosniff');
  if (request.method !== 'GET' || request.headers.host !== '127.0.0.1:4173') {
    response.writeHead(404).end();
    return;
  }

  const path = request.url.split('?')[0];
  if (path === '/config.json') {
    response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({ authority }));
    return;
  }

  const file = files.get(path);
  if (!file) {
    response.writeHead(404).end();
    return;
  }

  try {
    const data = await readFile(new URL(file[0], import.meta.url));
    response.writeHead(200, { 'Content-Type': file[1] }).end(data);
  } catch {
    response.writeHead(500).end('Build the web probe with npm run build before starting it.');
  }
});

server.on('error', () => {
  console.error('Could not listen on the registered loopback origin.');
  process.exitCode = 1;
});
server.listen(4173, '127.0.0.1', () => console.log(`Web probe ready at ${origin}`));

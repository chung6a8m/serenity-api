import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

const authority = process.env.SAPI_PROBE_AUTHORITY;
const probeOrigin = 'http://127.0.0.1:4173';
const dotnetDll = fileURLToPath(new URL(
  '../dotnet-probe/bin/Debug/net10.0/SerenityApi.DotnetProbe.dll', import.meta.url));
const accounts = [
  ['reader', process.env.SAPI_PROBE_READER_USER, process.env.SAPI_PROBE_READER_PASSWORD],
  ['denied', process.env.SAPI_PROBE_DENIED_USER, process.env.SAPI_PROBE_DENIED_PASSWORD],
];

if (!authority || accounts.some(([, user, password]) => !user || !password)) {
  console.error('Set SAPI_PROBE_AUTHORITY and both synthetic account credentials.');
  process.exit(2);
}

// The test browser needs neither the SQL connection nor the fixture credentials.
const childEnvironment = Object.fromEntries(Object.entries(process.env)
  .filter(([key]) => !/^(SAPI_PROBE_(READER|DENIED)_|SAPI_SQL_TEST_CONNECTION|ConnectionStrings__)/i.test(key)));

function child(command, args, extraEnvironment = {}) {
  return spawn(command, args, {
    env: { ...childEnvironment, ...extraEnvironment },
    stdio: ['ignore', 'pipe', 'ignore'],
    windowsHide: true,
  });
}

async function waitForLine(process, matches) {
  const output = createInterface(process.stdout);
  const stop = () => output.close();
  const timer = setTimeout(stop, 15_000);
  process.once('exit', stop);
  try {
    for await (const line of output) {
      if (matches(line)) return line;
    }
    throw new Error('Process did not emit its expected readiness signal.');
  } finally {
    clearTimeout(timer);
    output.close();
    process.off('exit', stop);
  }
}

async function stop(process) {
  if (process?.pid && process.exitCode === null && process.signalCode === null) {
    const exited = once(process, 'exit');
    process.kill();
    await exited;
  }
}

async function signIn(page, user, password) {
  await page.getByRole('heading', { name: 'Sign in' }).waitFor({ timeout: 10_000 });
  await page.getByLabel('Username').fill(user);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click({ timeout: 10_000 });
  await page.getByRole('heading', { name: 'Authorize access' }).waitFor({ timeout: 10_000 });
  await page.getByRole('button', { name: 'Allow' }).click({ timeout: 10_000 });
}

let browser;
let web;
let native;
let stage = 'start web probe';
try {
  web = child(process.execPath, [fileURLToPath(new URL('./server.mjs', import.meta.url))]);
  await waitForLine(web, line => line === `Web probe ready at ${probeOrigin}`);
  stage = 'start Chrome';
  browser = await chromium.launch({ channel: 'chrome' });
  console.log(`Chrome ${browser.version()}`);

  for (const [mode, user, password] of accounts) {
    stage = `web probe ${mode}`;
    const context = await browser.newContext();
    const page = await context.newPage();
    await page.goto(probeOrigin, { timeout: 10_000 });
    await page.getByRole('button', { name: mode === 'reader' ? 'Check Warehouse reads' : 'Check access denial' })
      .click({ timeout: 10_000 });
    await signIn(page, user, password);
    const webResult = mode === 'reader'
      ? 'List 200, Retrieve 200, synthetic fixture and field selection match'
      : 'List 403, Retrieve 403, AccessDenied';
    await page.getByText(webResult, { exact: true }).waitFor({ timeout: 10_000 });
    console.log(`Web probe ${mode}: ${webResult}`);
    await context.close();

    stage = `.NET probe ${mode}`;
    native = child('dotnet', [dotnetDll, mode], { SAPI_PROBE_BROWSER_STDIO: '1' });
    const exited = once(native, 'exit');
    const launch = await waitForLine(native, line => line.startsWith('AUTHORIZE '));
    const authorize = new URL(launch.slice('AUTHORIZE '.length));
    if (authorize.origin !== new URL(authority).origin || authorize.pathname !== '/connect/authorize') {
      throw new Error('Unexpected authorization endpoint.');
    }

    const nativeContext = await browser.newContext();
    const nativePage = await nativeContext.newPage();
    const result = waitForLine(native, line => line === webResult);
    // Attach a rejection handler immediately while the browser flow runs.
    result.catch(() => {});
    if (mode === 'reader') {
      const rejected = await nativeContext.request.get('http://127.0.0.1:4174/callback?state=mismatch&code=unused');
      if (rejected.status() !== 400 || !(await rejected.text()).includes('callback state did not match')) {
        throw new Error('The .NET probe accepted mismatched state.');
      }
      console.log('.NET probe rejects mismatched callback state before exchanging code');
    }
    await nativePage.goto(authorize.href, { timeout: 10_000 });
    await signIn(nativePage, user, password);
    await result;
    const [exitCode] = await exited;
    if (exitCode !== 0) throw new Error('The .NET probe exited unsuccessfully.');
    console.log(`.NET probe ${mode}: ${webResult}`);
    await nativeContext.close();
  }

  stage = 'web probe callback state mismatch';
  const context = await browser.newContext();
  let tokenRequests = 0;
  context.on('request', request => {
    const url = new URL(request.url());
    if (url.origin === new URL(authority).origin && url.pathname === '/connect/token') tokenRequests++;
  });
  // Change the callback the client sees before its TypeScript entry point runs.
  // The browser follows the real consent redirect and receives a real code.
  await context.addInitScript(origin => {
    const callback = new URL(location.href);
    if (callback.origin === origin && callback.pathname === '/callback' &&
        callback.searchParams.has('code') && callback.searchParams.has('state')) {
      callback.searchParams.set('state', 'mismatch');
      history.replaceState(null, '', callback);
    }
  }, probeOrigin);
  const page = await context.newPage();
  await page.goto(probeOrigin, { timeout: 10_000 });
  await page.getByRole('button', { name: 'Check Warehouse reads' }).click({ timeout: 10_000 });
  await signIn(page, accounts[0][1], accounts[0][2]);
  await page.getByText('Proof failed at callback state.', { exact: true }).waitFor({ timeout: 10_000 });
  if (tokenRequests !== 0) throw new Error('The web probe exchanged a code after a state mismatch.');
  console.log('Web probe rejects mismatched callback state before exchanging code');
  await context.close();
} catch {
  console.error(`Proof failed at ${stage}.`);
  process.exitCode = 1;
} finally {
  await browser?.close();
  await stop(native);
  await stop(web);
}

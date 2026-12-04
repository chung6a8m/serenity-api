import { spawn, spawnSync } from 'node:child_process';
import { createHash, randomBytes } from 'node:crypto';
import { once } from 'node:events';
import { resolve } from 'node:path';

const sqlServer = 'localhost';
const database = 'SapiClients_' + randomBytes(16).toString('hex');
const hostDll = resolve('src/SerenityApi.Web/bin/Debug/net10.0/SerenityApi.Web.dll');
const hostEnvironment = {
  ...process.env,
  ASPNETCORE_ENVIRONMENT: 'Development',
  Authentication__EnableProofClient: 'true',
  ConnectionStrings__Default__ProviderName: 'Microsoft.Data.SqlClient',
  ConnectionStrings__Default__ConnectionString:
    'Server=' + sqlServer + ';Database=' + database + ';Integrated Security=True;Encrypt=True;TrustServerCertificate=True',
};

function account(role) {
  const username = 'sapi-client-' + role;
  const password = randomBytes(32).toString('base64url');
  const salt = randomBytes(5).toString('hex');
  const hash = createHash('sha512').update(password + salt).digest('base64').replace(/=+$/, '');
  return { username, password, salt, hash };
}

function sql(databaseName, query) {
  const result = spawnSync('sqlcmd', ['-S', sqlServer, '-d', databaseName, '-E', '-C', '-b', '-l', '5', '-X1'], {
    input: query + '\nGO\n',
    stdio: ['pipe', 'ignore', 'ignore'],
    windowsHide: true,
  });
  return result.status === 0;
}

async function authorityOf(host) {
  const listening = new Promise((resolveAuthority, reject) => {
    const timeout = setTimeout(() => reject(new Error('Kestrel startup timed out')), 15_000);
    host.once('error', reject);
    host.once('exit', () => reject(new Error('Kestrel exited before listening')));
    host.stdout.setEncoding('utf8');
    let output = '';
    host.stdout.on('data', chunk => {
      output = (output + chunk).slice(-4096);
      const match = /Now listening on: https:\/\/127\.0\.0\.1:(\d+)/.exec(output);
      if (match) {
        clearTimeout(timeout);
        resolveAuthority('https://localhost:' + match[1]);
      }
    });
  });
  return listening;
}

let stage = 'create synthetic database';
let databaseCreated = false;
let host;
try {
  if (!sql('master', 'CREATE DATABASE [' + database + '];')) throw new Error();
  databaseCreated = true;

  stage = 'migrate SQL Server';
  if (spawnSync('dotnet', [hostDll, '--migrate'], {
    env: hostEnvironment, stdio: 'ignore', windowsHide: true,
  }).status !== 0) throw new Error();

  stage = 'seed synthetic warehouse and users';
  const reader = account('reader');
  const denied = account('denied');
  const users = [reader, denied].map(user =>
    "('" + user.username + "', '" + user.username.toUpperCase() + "', '" + user.username + "', 'site', '" +
    user.hash + "', '" + user.salt + "', SYSUTCDATETIME(), 1, 1)").join(',\n');
  if (!sql(database, [
    'INSERT dbo.Users (Username, NormalizedUsername, DisplayName, Source, PasswordHash, PasswordSalt, InsertDate, InsertUserId, IsActive) VALUES ' + users + ';',
    "INSERT dbo.UserPermissions (UserId, PermissionKey, Granted) SELECT UserId, 'Warehouse:Read', 1 FROM dbo.Users WHERE Username = '" + reader.username + "';",
    "INSERT dbo.Warehouses (WarehouseId, Code, Name, Note) VALUES ('00000000-0000-4000-8000-000000000001', 'SAPI-DEMO', 'Synthetic Warehouse', 'Synthetic note');",
  ].join('\n'))) throw new Error();

  stage = 'start Kestrel HTTPS';
  host = spawn('dotnet', [hostDll, '--urls', 'https://127.0.0.1:0'], {
    env: hostEnvironment, stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true,
  });
  const authority = await authorityOf(host);

  stage = 'run web and .NET probes';
  const driver = spawn(process.execPath, [resolve('clients/web-probe/prove.mjs')], {
    cwd: resolve('clients/web-probe'),
    windowsHide: true,
    stdio: 'inherit',
    env: {
      ...process.env,
      SAPI_PROBE_AUTHORITY: authority,
      SAPI_PROBE_READER_USER: reader.username,
      SAPI_PROBE_READER_PASSWORD: reader.password,
      SAPI_PROBE_DENIED_USER: denied.username,
      SAPI_PROBE_DENIED_PASSWORD: denied.password,
    },
  });
  const [exitCode] = await once(driver, 'exit');
  if (exitCode !== 0) throw new Error();
} catch {
  console.error('SAPI-00C client proof failed at: ' + stage);
  process.exitCode = 1;
} finally {
  if (host?.pid && host.exitCode === null && host.signalCode === null) {
    const exited = once(host, 'exit');
    host.kill();
    await exited;
  }
  if (databaseCreated && !sql('master', 'ALTER DATABASE [' + database +
      '] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [' + database + '];')) {
    console.error('Could not drop the synthetic database ' + database);
    process.exitCode = 1;
  }
}

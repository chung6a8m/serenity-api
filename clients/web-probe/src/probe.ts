import * as oauth from 'oauth4webapi';

type Mode = 'reader' | 'denied';
type Transaction = { mode: Mode; state: string; verifier: string; expires: number };
type JsonObject = Record<string, unknown>;
type TokenSet = { access: string; refresh: string; expires: number };

const callback = new URL('/callback', location.origin);
const client: oauth.Client = { client_id: 'sapi-web-probe' };
const transactionKey = 'sapi-proof-transaction';
const warehouseId = '00000000-0000-4000-8000-000000000001';
const result = document.querySelector<HTMLElement>('#result')!;
const refreshButton = document.querySelector<HTMLButtonElement>('#refresh')!;
const signInAgain = document.querySelector<HTMLButtonElement>('#reauthenticate')!;
let stage = 'load configuration';

function assert(condition: unknown): asserts condition {
  if (!condition) throw new Error();
}

function isObject(value: unknown): value is JsonObject {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

async function authorize(server: oauth.AuthorizationServer, mode: Mode, forceLogin = false) {
  const state = oauth.generateRandomState();
  const verifier = oauth.generateRandomCodeVerifier();
  const transaction: Transaction = { mode, state, verifier, expires: Date.now() + 5 * 60 * 1000 };
  const url = new URL(server.authorization_endpoint!);
  url.search = new URLSearchParams({
    client_id: client.client_id,
    redirect_uri: callback.href,
    response_type: 'code',
    scope: 'warehouse.read offline_access',
    state,
    code_challenge: await oauth.calculatePKCECodeChallenge(verifier),
    code_challenge_method: 'S256',
  }).toString();
  if (forceLogin) url.searchParams.set('prompt', 'login');
  sessionStorage.setItem(transactionKey, JSON.stringify(transaction));
  location.assign(url);
}

function tokenRequestOptions() {
  return {
    signal: AbortSignal.timeout(10_000),
    [oauth.customFetch]: (url: string, options: RequestInit) => fetch(url, { ...options, credentials: 'omit' }),
  };
}

function tokenSet(response: oauth.TokenEndpointResponse): TokenSet {
  const { access_token, refresh_token, token_type, expires_in } = response;
  assert(token_type.toLowerCase() === 'bearer' && access_token.length > 0 && refresh_token &&
    typeof expires_in === 'number' && Number.isFinite(expires_in) && expires_in > 0);
  return { access: access_token, refresh: refresh_token, expires: performance.now() + expires_in * 1000 };
}

class ReauthenticationRequired extends Error {}

// Each page holds its own family in memory. Concurrent callers share the one pending rotation.
class TokenSession {
  private pending?: Promise<string>;

  constructor(private readonly server: oauth.AuthorizationServer, private tokens: TokenSet | undefined) {}

  access(forceRefresh = false): Promise<string> {
    if (this.pending) return this.pending;
    if (!this.tokens) return Promise.reject(new ReauthenticationRequired());
    if (!forceRefresh && this.tokens.expires - performance.now() > 30_000) return Promise.resolve(this.tokens.access);
    this.pending = this.rotate(this.tokens.refresh);
    return this.pending;
  }

  private async rotate(previousRefresh: string): Promise<string> {
    try {
      const response = await oauth.refreshTokenGrantRequest(this.server, client, oauth.None(), previousRefresh,
        tokenRequestOptions());
      const replacement = tokenSet(await oauth.processRefreshTokenResponse(this.server, client, response));
      assert(replacement.refresh !== previousRefresh);
      this.tokens = replacement;
      return replacement.access;
    } catch {
      // The response may have been lost after the authority committed rotation.
      this.tokens = undefined;
      throw new ReauthenticationRequired();
    } finally {
      this.pending = undefined;
    }
  }
}

async function request(authority: string, action: string, body: object, token: string, status: number) {
  const response = await fetch(new URL(`/api/v1/Warehouse/${action}`, authority), {
    method: 'POST',
    credentials: 'omit',
    redirect: 'error',
    cache: 'no-store',
    headers: {
      Accept: 'application/json',
      'Content-Type': 'application/json',
      Authorization: `Bearer ${token}`,
    },
    body: JSON.stringify(body),
    signal: AbortSignal.timeout(10_000),
  });
  assert(response.status === status && response.headers.get('content-type')?.startsWith('application/json'));
  const payload: unknown = await response.json();
  assert(isObject(payload));
  return payload;
}

function isFixture(row: unknown): row is JsonObject {
  return isObject(row) && row.WarehouseId === warehouseId &&
    row.Code === 'SAPI-DEMO' && row.Name === 'Synthetic Warehouse';
}

function isDenied(body: JsonObject, dataProperty: string): boolean {
  return isObject(body.Error) && body.Error.Code === 'AccessDenied' &&
    typeof body.Error.Message === 'string' && !Object.hasOwn(body, dataProperty);
}

async function verifyWarehouse(authority: string, mode: Mode, session: TokenSession, forceRefresh: boolean) {
  stage = forceRefresh ? 'refresh' : 'resolve access';
  const [listToken, detailToken] = await Promise.all([session.access(forceRefresh), session.access(forceRefresh)]);
  const status = mode === 'reader' ? 200 : 403;
  stage = 'List contract';
  const list = await request(authority, 'List', { Skip: 0, Take: 1, ExcludeTotalCount: false }, listToken, status);
  stage = 'Retrieve contract';
  const detail = await request(authority, 'Retrieve', { EntityId: warehouseId }, detailToken, status);
  const prefix = forceRefresh ? 'Refresh succeeded. ' : '';
  if (mode === 'reader') {
    stage = 'read contract';
    assert(list.Skip === 0 && list.Take === 1 && list.TotalCount === 1 &&
      Array.isArray(list.Entities) && list.Entities.length === 1 && isFixture(list.Entities[0]));
    assert(isFixture(detail.Entity) && detail.Entity.Note === 'Synthetic note');
    stage = 'field selection contract';
    const selected = await request(authority, 'Retrieve',
      { EntityId: warehouseId, ExcludeColumns: ['Note'] }, await session.access(), status);
    assert(isFixture(selected.Entity) && !Object.hasOwn(selected.Entity, 'Note'));
    result.textContent = prefix + 'List 200, Retrieve 200, synthetic fixture and field selection match';
  } else {
    stage = 'denial contract';
    assert(isDenied(list, 'Entities') && isDenied(detail, 'Entity'));
    result.textContent = prefix + 'List 403, Retrieve 403, AccessDenied';
  }
}

function fail() {
  result.textContent = `Proof failed at ${stage}.`;
  document.querySelector<HTMLElement>('#restart')!.hidden = false;
}

async function run() {
  // Discard the visible callback URL and persist no authorization code or token.
  const current = new URL(location.href);
  if (current.pathname === callback.pathname) history.replaceState(null, '', callback.pathname);
  const config = await fetch('/config.json', { cache: 'no-store' });
  assert(config.ok);
  const { authority } = await config.json() as { authority: string };
  const server: oauth.AuthorizationServer = {
    issuer: new URL('/', authority).href,
    authorization_endpoint: new URL('/connect/authorize', authority).href,
    token_endpoint: new URL('/connect/token', authority).href,
  };

  if (current.pathname !== callback.pathname) {
    document.querySelector<HTMLElement>('#actions')!.hidden = false;
    result.textContent = '';
    for (const mode of ['reader', 'denied'] as const) {
      document.querySelector(`#${mode}`)!.addEventListener('click', () => {
        stage = 'authorize';
        authorize(server, mode).catch(fail);
      }, { once: true });
    }
    return;
  }

  stage = 'callback state';
  const entry = sessionStorage.getItem(transactionKey);
  sessionStorage.removeItem(transactionKey);
  assert(entry);
  const { mode, state, verifier, expires } = JSON.parse(entry) as Transaction;
  assert((mode === 'reader' || mode === 'denied') && typeof state === 'string' &&
    typeof verifier === 'string' && Date.now() < expires);
  const parameters = oauth.validateAuthResponse(server, client, current, state);
  stage = 'token exchange';
  const exchange = await oauth.authorizationCodeGrantRequest(
    server, client, oauth.None(), parameters, callback.href, verifier, tokenRequestOptions());
  const session = new TokenSession(server, tokenSet(await oauth.processAuthorizationCodeResponse(server, client, exchange)));
  async function check(forceRefresh: boolean) {
    refreshButton.hidden = true;
    if (forceRefresh) result.textContent = 'Refreshing session…';
    try {
      await verifyWarehouse(authority, mode, session, forceRefresh);
      refreshButton.hidden = false;
    } catch (error) {
      if (!(error instanceof ReauthenticationRequired)) throw error;
      result.textContent = 'Sign in again to continue.';
      signInAgain.hidden = false;
    }
  }

  refreshButton.addEventListener('click', () => check(true).catch(fail));
  signInAgain.addEventListener('click', () => authorize(server, mode, true).catch(fail), { once: true });
  await check(false);
  document.querySelector<HTMLElement>('#restart')!.hidden = false;
}

run().catch(fail);

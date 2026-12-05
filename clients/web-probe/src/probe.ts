import * as oauth from 'oauth4webapi';
import { ApiClient, type WarehouseRow } from '../../typescript-sdk/src/generated.js';
import { RefreshSession, ReauthenticationRequired } from '../../typescript-sdk/src/refresh-session.js';
import { ApiError, ApiTransport } from '../../typescript-sdk/src/transport.js';
import { openWarehouse } from './warehouse.js';
import type { WarehouseContinuation } from './warehouse-draft.js';

type Mode = 'reader' | 'denied';
type SignInMode = Mode | 'warehouse';
type Transaction = { mode: SignInMode; state: string; verifier: string; expires: number;
  continuation?: WarehouseContinuation };

const callback = new URL('/callback', location.origin);
const client: oauth.Client = { client_id: 'sapi-web-probe' };
const transactionKey = 'sapi-proof-transaction';
const warehouseId = '00000000-0000-4000-8000-000000000001';
const result = document.querySelector<HTMLElement>('#result')!;
const refreshButton = document.querySelector<HTMLButtonElement>('#refresh')!;
const signInAgain = document.querySelector<HTMLButtonElement>('#reauthenticate')!;
const actions = document.querySelector<HTMLElement>('#actions')!;
let stage = 'load configuration';

function assert(condition: unknown): asserts condition {
  if (!condition) throw new Error();
}

async function authorize(server: oauth.AuthorizationServer, mode: SignInMode, forceLogin = false,
  continuation?: WarehouseContinuation) {
  const state = oauth.generateRandomState();
  const verifier = oauth.generateRandomCodeVerifier();
  const transaction: Transaction = { mode, state, verifier, expires: Date.now() + 5 * 60 * 1000, continuation };
  const url = new URL(server.authorization_endpoint!);
  url.search = new URLSearchParams({
    client_id: client.client_id,
    redirect_uri: callback.href,
    response_type: 'code',
    scope: mode === 'warehouse' ? 'warehouse.read warehouse.write offline_access' : 'warehouse.read offline_access',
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

function tokenSet(response: oauth.TokenEndpointResponse) {
  const { access_token, refresh_token, token_type, expires_in } = response;
  assert(token_type.toLowerCase() === 'bearer' && access_token.length > 0 && refresh_token &&
    typeof expires_in === 'number' && Number.isFinite(expires_in) && expires_in > 0);
  return { accessToken: access_token, refreshToken: refresh_token, expiresInSeconds: expires_in };
}

function isFixture(row: WarehouseRow): boolean {
  return row?.WarehouseId === warehouseId && row.Code === 'SAPI-DEMO' && row.Name === 'Synthetic Warehouse';
}

async function expectDenied(action: () => Promise<unknown>) {
  try {
    await action();
  } catch (error) {
    if (error instanceof ApiError && error.status === 403 &&
        error.serviceError?.Code === 'AccessDenied' && typeof error.serviceError.Message === 'string') return;
    throw error;
  }
  throw new Error();
}

async function verifyWarehouse(api: ApiClient, mode: Mode, session: RefreshSession, forceRefresh: boolean) {
  stage = forceRefresh ? 'refresh' : 'resolve access';
  if (forceRefresh) {
    const [first, second] = await Promise.all([session.refreshAccessToken(), session.refreshAccessToken()]);
    assert(first === second);
  }

  const timeout = () => AbortSignal.timeout(10_000);
  const prefix = forceRefresh ? 'Refresh succeeded. ' : '';
  const listBody = { Skip: 0, Take: 1, ExcludeTotalCount: false };
  const lookupBody = { Search: 'SAPI-DEMO', Take: 1 };
  const detailBody = { EntityId: warehouseId };
  stage = 'profile and sessions contract';
  const profile = await api.getMe(timeout());
  assert(typeof profile.Subject === 'string' &&
    profile.Permissions.includes('Warehouse:Read') === (mode === 'reader'));
  const sessions = await api.listSessions(timeout());
  assert(sessions.Entities.filter(entry => entry.IsCurrent).length === 1);

  if (mode === 'reader') {
    stage = 'List contract';
    const list = await api.warehouseList(listBody, timeout());
    assert(list.Skip === 0 && list.Take === 1 && list.TotalCount === 1 &&
      Array.isArray(list.Entities) && list.Entities.length === 1 && isFixture(list.Entities[0]));
    stage = 'Lookup contract';
    const lookup = await api.warehouseLookup(lookupBody, timeout());
    assert(lookup.Skip === 0 && lookup.Take === 1 && !lookup.More && lookup.Entities.length === 1 &&
      lookup.Entities[0].WarehouseId === warehouseId && lookup.Entities[0].Name === 'Synthetic Warehouse' &&
      Object.keys(lookup.Entities[0]).length === 2);
    stage = 'Retrieve contract';
    const detail = await api.warehouseRetrieve(detailBody, timeout());
    assert(isFixture(detail.Entity) && detail.Entity.Note === 'Synthetic note');
    stage = 'field selection contract';
    const selected = await api.warehouseRetrieve({ ...detailBody, ExcludeColumns: ['Note'] }, timeout());
    assert(isFixture(selected.Entity) && !Object.hasOwn(selected.Entity, 'Note'));
    result.textContent = prefix + 'List 200, Lookup 200, Retrieve 200, synthetic fixture and field selection match';
  } else {
    stage = 'denial contract';
    await expectDenied(() => api.warehouseList(listBody, timeout()));
    await expectDenied(() => api.warehouseLookup(lookupBody, timeout()));
    await expectDenied(() => api.warehouseRetrieve(detailBody, timeout()));
    result.textContent = prefix + 'List 403, Lookup 403, Retrieve 403, AccessDenied';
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
  function startSignIn(id: string, mode: SignInMode, forceLogin = false) {
    const button = document.querySelector<HTMLButtonElement>(`#${id}`)!;
    button.addEventListener('click', () => {
      button.disabled = true;
      stage = 'authorize';
      authorize(server, mode, forceLogin).catch(fail).finally(() => { button.disabled = false; });
    });
  }
  startSignIn('warehouse-sign-in', 'warehouse');
  startSignIn('warehouse-switch', 'warehouse', true);
  startSignIn('reader', 'reader');
  startSignIn('denied', 'denied');

  if (current.pathname !== callback.pathname) {
    sessionStorage.removeItem(transactionKey);
    actions.hidden = false;
    result.textContent = '';
    return;
  }

  stage = 'callback state';
  const entry = sessionStorage.getItem(transactionKey);
  sessionStorage.removeItem(transactionKey);
  assert(entry);
  const { mode, state, verifier, expires, continuation } = JSON.parse(entry) as Transaction;
  assert((mode === 'reader' || mode === 'denied' || mode === 'warehouse') && typeof state === 'string' &&
    typeof verifier === 'string' && Date.now() < expires);
  const parameters = oauth.validateAuthResponse(server, client, current, state);
  stage = 'token exchange';
  const exchange = await oauth.authorizationCodeGrantRequest(
    server, client, oauth.None(), parameters, callback.href, verifier, tokenRequestOptions());
  const initial = tokenSet(await oauth.processAuthorizationCodeResponse(server, client, exchange));
  const session = new RefreshSession(initial, async previousRefresh => {
    const response = await oauth.refreshTokenGrantRequest(server, client, oauth.None(), previousRefresh,
      tokenRequestOptions());
    return tokenSet(await oauth.processRefreshTokenResponse(server, client, response));
  });
  window.addEventListener('pagehide', () => session.clear(), { once: true });
  const api = new ApiClient(new ApiTransport(authority, session.getAccessToken));
  if (mode === 'warehouse') {
    history.replaceState(null, '', '/');
    const restart = document.querySelector<HTMLElement>('#restart')!;
    restart.hidden = false;
    await openWarehouse(api, session, continuation, draft => {
      restart.hidden = !!draft?.draft.pendingCreate;
      signInAgain.hidden = false;
      result.textContent = 'Sign in again to continue.';
      signInAgain.addEventListener('click', () => authorize(server, mode, true, draft).catch(fail), { once: true });
    }, () => {
      history.replaceState(null, '', '/');
      actions.hidden = false;
      result.textContent = '';
      restart.hidden = true;
    });
    return;
  }
  const proofMode = mode;
  async function check(forceRefresh: boolean) {
    refreshButton.hidden = true;
    if (forceRefresh) result.textContent = 'Refreshing session…';
    try {
      await verifyWarehouse(api, proofMode, session, forceRefresh);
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

window.addEventListener('pageshow', event => {
  if (event.persisted) location.replace('/');
});
run().catch(fail);

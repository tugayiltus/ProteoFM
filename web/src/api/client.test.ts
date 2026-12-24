// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from 'vitest';
import { FakeApi, problem } from '../../test/fakeApi';
import { ApiError, api, forgetToken, unwrap } from './client';

const change = { displayName: 'Pat', locale: 'tr', timeZone: null, version: 1 };
const save = () => unwrap(api.PUT('/api/v1/profile', { body: change }));

const serve = (routes: ConstructorParameters<typeof FakeApi>[0]) => {
  const server = new FakeApi(routes);
  vi.stubGlobal('fetch', server.handle);
  return server;
};

beforeEach(forgetToken);

test('a write carries the antiforgery token, and a read does not ask for one', async () => {
  const server = serve({ 'GET /profile': change, 'PUT /profile': change });

  await unwrap(api.GET('/api/v1/profile'));
  expect(server.calls.map((call) => call.route)).toEqual(['GET /profile']);
  await save();
  await save();

  expect(server.calls.filter((call) => call.route === 'GET /antiforgery')).toHaveLength(1);
  expect(server.calls.at(-1)?.headers.get('X-CSRF-TOKEN')).toBe('token-1');
});

test('an outdated token is replaced once and the same body is sent again', async () => {
  const server = serve({});
  server.on({
    'PUT /profile': () =>
      server.calls.at(-1)?.headers.get('X-CSRF-TOKEN') === 'token-1' ? problem(400, 'antiforgery.invalid') : change,
  });

  await expect(save()).resolves.toEqual(change);
  expect(server.sent('PUT /profile')).toEqual([change, change]);
});

test('a token that is always refused does not loop', async () => {
  const server = serve({ 'PUT /profile': problem(400, 'antiforgery.invalid') });

  await expect(save()).rejects.toMatchObject({ code: 'antiforgery.invalid' });
  expect(server.sent('PUT /profile')).toHaveLength(2);
});

test('a problem keeps its code, its field errors and the waiting time', async () => {
  serve({
    'PUT /profile': problem(400, 'validation.failed', { errors: { displayName: ['required'] } }),
    'GET /profile': problem(429, 'rate_limited', {}, { 'Retry-After': '30' }),
  });

  await expect(save()).rejects.toMatchObject({
    status: 400, code: 'validation.failed', fields: { displayName: ['required'] },
  });
  await expect(unwrap(api.GET('/api/v1/profile'))).rejects.toMatchObject({ code: 'rate_limited', retryAfter: 30 });
});

test('an answer that is not from the API still becomes a problem', async () => {
  serve({ 'GET /profile': new Response('<h1>Bad gateway</h1>', { status: 502 }) });

  await expect(unwrap(api.GET('/api/v1/profile'))).rejects.toMatchObject({ status: 502, code: 'server.error' });
});

test('a lost connection becomes a problem of its own', async () => {
  vi.stubGlobal('fetch', () => Promise.reject(new TypeError('Failed to fetch')));

  const result = unwrap(api.GET('/api/v1/profile'));
  await expect(result).rejects.toBeInstanceOf(ApiError);
  await expect(result).rejects.toMatchObject({ status: 0, code: 'network' });
});

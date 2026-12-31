// @vitest-environment jsdom
import { QueryClientProvider } from '@tanstack/react-query';
import { act, renderHook, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { leaveFalseClock } from '../../../test/clock';
import { carryDevice, FIX, leaveDevice, NOT_FOUND, REFUSED } from '../../../test/device';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, SOUTH } from '../../../test/people';
import { onSharing, OWN, OWN_SESSION, sharingState, TERMS } from '../../../test/sharing';
import { forgetVisibility, showPage } from '../../../test/visible';
import { createQueryClient } from '../../api/queries';
import { changeHere } from './here';
import { ownSharingQuery } from './sharing';
import { useSharingSender } from './useSharingSender';

const PAGE = '/profile/location-sharing';
const SIGN = 'This browser sends your position';
const POINTS = `POST ${OWN}/points`;
const FIRST_MS = 5000;
const SAMPLING_MS = TERMS.samplingSeconds * 1000;

const pass = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
});

afterEach(() => {
  leaveFalseClock();
  leaveDevice();
  forgetVisibility();
});

/** Opens the page and starts, as a person does. The server knows the session from then on. */
async function share(more: Record<string, Handler | Reply> = {}, session: Parameters<typeof sharingState>[0] = {}) {
  const device = carryDevice();
  let state = sharingState();
  const api = onSharing(new FakeApi({ 'GET /me': administrator() }), {
    [`GET ${OWN}`]: () => state,
    [`POST ${OWN}/start`]: () => {
      state = sharingState(session);
      return state;
    },
    [POINTS]: { isStored: true },
    ...more,
  });
  const app = await openApp(PAGE, api);
  await app.user.click(await screen.findByRole('button', { name: 'Agree and start' }));
  await screen.findByText(SIGN);
  return { ...app, api, device };
}

test('one position is measured and sent at a time, at the pace of the organization', async () => {
  const { api, device } = await share();
  expect(device.watches.size).toBe(0);

  await pass(FIRST_MS);
  expect(device.watches.size).toBe(1);
  device.find();
  await vi.waitFor(() => expect(api.sent(POINTS)).toHaveLength(1));
  expect(api.sent(POINTS)[0]).toMatchObject({ latitude: FIX.latitude, longitude: FIX.longitude, accuracyMeters: FIX.accuracy });
  expect(device.watches.size).toBe(0);

  await pass(SAMPLING_MS / 2);
  expect(device.watches.size).toBe(0);
  await pass(SAMPLING_MS / 2);
  expect(device.watches.size).toBe(1);
});

test('the sending goes on while the person works on another page of the app', async () => {
  const { device, router } = await share();
  await act(() => router.navigate('/menu'));

  expect(await screen.findByText(SIGN)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Show sharing' })).toHaveAttribute('href', PAGE);
  await pass(FIRST_MS);
  expect(device.watches.size).toBe(1);
});

test('a page that nobody can see measures nothing', async () => {
  const { device } = await share();
  await pass(FIRST_MS);
  showPage(false);
  expect(device.watches.size).toBe(0);
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);

  showPage(true);
  await pass(FIRST_MS);
  expect(device.watches.size).toBe(1);
});

test.each([['Pause', 'pause', { isPaused: true }], ['Stop sharing', 'stop', null]] as const)('%s ends the measuring before the server answers', async (name, step, session) => {
  const { device, user } = await share({ [`POST ${OWN}/${step}`]: sharingState(session) });
  await pass(FIRST_MS);
  expect(device.watches.size).toBe(1);
  await user.click(screen.getByRole('button', { name }));

  await vi.waitFor(() => expect(device.watches.size).toBe(0));
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);
});

test('a refusal of the server ends the sending and is explained', async () => {
  const { api, device } = await share({ [POINTS]: problem(409, 'sharing.policy_changed') });
  await pass(FIRST_MS);
  device.find();

  await expectAlert('The rules for live positions have changed.');
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
  expect(await screen.findByText('Sharing is on, but this page sends no position')).toBeInTheDocument();
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);
  expect(api.sent(POINTS)).toHaveLength(1);
});

test('a position that was lost on its way is not sent later', async () => {
  let isDown = true;
  const { api, device } = await share({ [POINTS]: () => (isDown ? problem(503, 'server.unavailable') : { isStored: true }) });
  await pass(FIRST_MS);
  device.find();
  expect(await screen.findByText(/The last position did not arrive/)).toBeInTheDocument();
  expect(screen.getByText(SIGN)).toBeInTheDocument();

  isDown = false;
  await pass(SAMPLING_MS);
  expect(api.sent(POINTS)).toHaveLength(1);
  device.find();
  await vi.waitFor(() => expect(api.sent(POINTS)).toHaveLength(2));
  const [lost, next] = api.sent(POINTS) as { measuredAt: string }[];
  expect(next?.measuredAt).not.toBe(lost?.measuredAt);
  await vi.waitFor(() => expect(screen.queryByText(/The last position did not arrive/)).not.toBeInTheDocument());
});

test('a permission that the person takes back ends the sending', async () => {
  const { device } = await share();
  await pass(FIRST_MS);
  device.fail(REFUSED);

  await expectAlert('The browser refused the permission for your position');
  expect(screen.queryByText(SIGN)).not.toBeInTheDocument();
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);
});

test('a device that does not find itself tries again at the next time', async () => {
  const { api, device } = await share();
  await pass(FIRST_MS);
  device.fail(NOT_FOUND);

  await expectAlert('The device could not find the position');
  expect(screen.getByText(SIGN)).toBeInTheDocument();
  expect(api.sent(POINTS)).toEqual([]);
  await pass(SAMPLING_MS);
  expect(device.watches.size).toBe(1);
});

test('the end of the shift ends the sending', async () => {
  const { device } = await share({}, { endsAt: new Date(Date.now() + 30_000).toISOString() });
  await pass(FIRST_MS);
  expect(device.watches.size).toBe(1);
  await pass(30_000);

  expect(device.watches.size).toBe(0);
});

test('a session that is over ends the sending and signs the person out', async () => {
  let isOver = false;
  const { device } = await share({
    'GET /me': () => (isOver ? problem(401, 'auth.required') : administrator()),
    [POINTS]: () => {
      isOver = true;
      return problem(401, 'auth.required');
    },
  });
  await pass(FIRST_MS);
  device.find();

  await vi.waitFor(() => expect(screen.queryByRole('heading', { name: 'Share my position' })).not.toBeInTheDocument());
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);
});

test('a change of the organization ends the sending, and the browser keeps no position', async () => {
  const device = carryDevice();
  vi.stubGlobal('fetch', onSharing(new FakeApi({}), { [POINTS]: { isStored: true } }).handle);
  const client = createQueryClient();
  client.setQueryData(ownSharingQuery(NORTH.id).queryKey, sharingState({}));
  changeHere(client, NORTH.id, { sessionId: OWN_SESSION.id });
  const { rerender } = renderHook(({ orgId }) => useSharingSender(orgId), {
    initialProps: { orgId: NORTH.id },
    wrapper: ({ children }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>,
  });
  await pass(FIRST_MS);
  device.find();
  await pass(SAMPLING_MS);
  expect(device.watches.size).toBe(1);

  rerender({ orgId: SOUTH.id });
  expect(device.watches.size).toBe(0);
  rerender({ orgId: NORTH.id });
  await pass(SAMPLING_MS * 2);
  expect(device.watches.size).toBe(0);

  const kept = JSON.stringify([client.getQueryCache().getAll().map(({ state }) => state), { ...localStorage }, { ...sessionStorage }]);
  expect(kept).not.toContain(String(FIX.latitude));
  expect(kept).not.toContain(String(FIX.longitude));
});

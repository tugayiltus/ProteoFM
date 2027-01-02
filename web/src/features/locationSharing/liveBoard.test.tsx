// @vitest-environment jsdom
import { act, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { leaveFalseClock } from '../../../test/clock';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { FakeEventSource } from '../../../test/live';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';
import { BOARD, liveBoard, livePerson, onSharing } from '../../../test/sharing';
import { forgetVisibility, showPage } from '../../../test/visible';

const PAGE = `/dispatch/live?site=${SITE.id}`;
const SHOWN = '41.01230, 29.04560';
const AWAY = 'The live connection is gone. It is tried again by itself.';
const ENDED = 'You can no longer see the live positions of this site';
const NEXT_TRY_MS = 15_000;
const SILENCE_MS = 45_000;

const pass = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

const server = (more: Record<string, Handler | Reply> = {}) => onSharing(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewLocations', facilityIds: null }, { permission: 'ViewLiveLocations', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}), more);

/** The streams of the board. The app can hold other live connections too. */
const streams = () => FakeEventSource.instances.filter(({ url }) => url.includes('/dispatch/live/stream'));

function stream() {
  const last = streams().at(-1);
  if (!last) {
    throw new Error('The page follows no board');
  }

  return last;
}

const tell = (kind: 'Changed' | 'Alive' | 'Ended') => act(() => stream().onmessage?.({ data: JSON.stringify({ kind }) }));

const interrupt = (isRefused = false) => act(() => {
  const source = stream();
  source.readyState = isRefused ? FakeEventSource.CLOSED : 0;
  source.onerror?.();
});

async function openBoard(api = server()) {
  const app = await openApp(PAGE, api);
  await waitFor(() => expect(streams()).toHaveLength(1));
  tell('Changed');
  await screen.findByText(SHOWN);
  return { ...app, api };
}

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
});

afterEach(() => {
  leaveFalseClock();
  forgetVisibility();
});

test('nothing is read before a site is chosen', async () => {
  const api = server();
  const { user, address } = await openApp('/dispatch/live', api);
  expect(await screen.findByRole('heading', { name: 'Choose a site' })).toBeInTheDocument();
  expect(streams()).toEqual([]);

  await chooseEntry(user, screen.getByRole('button', { name: /^Site/ }), SITE.name);
  await waitFor(() => expect(address()).toBe(PAGE));
  await waitFor(() => expect(stream().url).toContain(`facilityId=${SITE.id}`));
  expect(api.asked(`GET ${BOARD}`)).toEqual([]);
});

test('somebody with one site sees it at once', async () => {
  const { address } = await openApp('/dispatch/live', server().on({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => [SITE] }));
  await waitFor(() => expect(address()).toBe(PAGE));
  await waitFor(() => expect(stream().url).toContain(`facilityId=${SITE.id}`));
});

test('the board names the person, the time, the accuracy and the end of the shift, without a map', async () => {
  await openBoard();

  const table = within(screen.getByRole('table', { name: 'Live positions' }));
  expect(table.getByText('Example Technician')).toBeInTheDocument();
  expect(table.getByText('Accurate to about 12 m')).toBeInTheDocument();
  expect(table.getByRole('columnheader', { name: 'End of the shift' })).toBeInTheDocument();
  expect(table.queryByText('Old position')).not.toBeInTheDocument();
  expect(table.queryByRole('link')).not.toBeInTheDocument();
});

test('an old or inaccurate position and a break stand there in words', async () => {
  const { point } = livePerson();
  await openBoard(server({
    [`GET ${BOARD}`]: () => liveBoard(
      livePerson({ point: point && { ...point, isOld: true, isInaccurate: true } }),
      livePerson({ sessionId: 'second', isPaused: true, point: null }),
    ),
  }));

  expect(screen.getByText('Old position')).toBeInTheDocument();
  expect(screen.getByText('Inaccurate')).toBeInTheDocument();
  expect(screen.getByText('Paused')).toBeInTheDocument();
  expect(screen.getByText('None so far')).toBeInTheDocument();
});

test('a position gets old on the screen although nothing comes any more', async () => {
  const { api } = await openBoard();
  for (let sign = 0; sign < 10; sign += 1) {
    await pass(20_000);
    tell('Alive');
  }

  expect(await screen.findByText('Old position')).toBeInTheDocument();
  expect(api.asked(`GET ${BOARD}`)).toHaveLength(1);
});

test('a change reads the board again', async () => {
  let people = [livePerson()];
  const { api } = await openBoard(server({ [`GET ${BOARD}`]: () => liveBoard(...people) }));
  people = [];
  tell('Changed');

  expect(await screen.findByText('Nobody shares a position in this site right now')).toBeInTheDocument();
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(api.asked(`GET ${BOARD}`)).toHaveLength(2);
});

test('a lost connection takes the positions off the screen at once, and the next change brings them back', async () => {
  await openBoard();
  interrupt();
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(screen.getByText(AWAY)).toBeInTheDocument();

  tell('Changed');
  expect(await screen.findByText(SHOWN)).toBeInTheDocument();
});

test('a connection that says nothing any more counts as lost', async () => {
  await openBoard();
  await pass(SILENCE_MS);
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(screen.getByText(AWAY)).toBeInTheDocument();

  await pass(NEXT_TRY_MS);
  expect(streams()).toHaveLength(2);
});

test('the end of the right takes the positions off the screen, and nothing is tried again', async () => {
  await openBoard();
  tell('Ended');
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(screen.getByText(ENDED)).toBeInTheDocument();

  await pass(NEXT_TRY_MS * 2);
  expect(streams()).toHaveLength(1);
});

test('a board that may not be read any more disappears', async () => {
  let isAllowed = true;
  await openBoard(server({ [`GET ${BOARD}`]: () => (isAllowed ? liveBoard(livePerson()) : problem(403, 'auth.forbidden')) }));
  isAllowed = false;
  tell('Changed');

  expect(await screen.findByText(ENDED)).toBeInTheDocument();
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
});

test('a refused connection is tried again later', async () => {
  await openBoard();
  interrupt(true);
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();

  await pass(NEXT_TRY_MS);
  expect(streams()).toHaveLength(2);
});

test('a page that nobody can see gives its connection back and forgets the positions', async () => {
  const { api } = await openBoard();
  showPage(false);
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(stream().readyState).toBe(FakeEventSource.CLOSED);
  expect(api.asked(`GET ${BOARD}`)).toHaveLength(1);

  showPage(true);
  await waitFor(() => expect(streams()).toHaveLength(2));
  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
});

test('another site shows nothing of the one before', async () => {
  const { router } = await openBoard();
  const before = stream();
  await act(() => router.navigate(`/dispatch/live?site=${OTHER_SITE.id}`));

  expect(screen.queryByText(SHOWN)).not.toBeInTheDocument();
  expect(before.readyState).toBe(FakeEventSource.CLOSED);
  expect(stream().url).toContain(`facilityId=${OTHER_SITE.id}`);
});

test('without a decision of the organization the board says so', async () => {
  await openApp(PAGE, server({ [`GET ${BOARD}`]: { ...liveBoard(), isCollecting: false, samplingSeconds: null } }));
  await waitFor(() => expect(streams()).toHaveLength(1));
  tell('Changed');

  expect(await screen.findByText('Nothing is collected.')).toBeInTheDocument();
});

test('without the right the page is closed', async () => {
  await openApp(PAGE, onSharing(new FakeApi({ 'GET /me': account() })));

  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument());
  expect(screen.queryByRole('heading', { name: 'Live positions' })).not.toBeInTheDocument();
  expect(streams()).toEqual([]);
});

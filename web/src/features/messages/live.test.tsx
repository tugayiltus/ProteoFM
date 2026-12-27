// @vitest-environment jsdom
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { connection, FakeEventSource, interrupt, say } from '../../../test/live';
import { DIRECT, message, ONE, onMessages, THREAD, WORKSHOP } from '../../../test/messages';
import { openApp } from '../../../test/openApp';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';

const PAGE = `/messages/${DIRECT.id}`;
const MESSAGES = `GET ${ONE}/messages`;
const PEOPLE = `GET ${ONE}/people`;
const AWAY = 'New messages do not arrive by themselves at the moment';
const CLOSED = 'You do not take part in this conversation';
/** Longer than the pause between two looks at who is there. */
const PRESENCE_MS = 31_000;
const LONG_AWAY_MS = 6 * 60_000;

const member = administrator({ permissions: WHOLE_ORGANIZATION });
const signedIn = (more: Record<string, Handler | Reply> = {}, thread = THREAD) => onMessages(new FakeApi({ 'GET /me': member }), thread).on(more);
const position = (last: number, read = 3) => ({ kind: 'Position' as const, conversationId: DIRECT.id, lastSequence: last, readSequence: read });
const ALIVE = { kind: 'Alive' as const };

/** What the polite region of the page says. */
const said = () => [...document.querySelectorAll('[data-astryx-live-region][aria-live="polite"]')].map((region) => region.textContent).join(' ');

/** Opens the conversation with a thread that the test makes longer. */
async function openThread(more: Record<string, Handler | Reply> = {}) {
  const thread = [...THREAD];
  const server = signedIn({
    [MESSAGES]: (_body, _path, query) => ({
      items: thread.filter((item) => item.sequence > Number(query?.get('after') ?? 0)), lastSequence: thread.length, hasMore: false,
    }),
    ...more,
  });
  const app = await openApp(PAGE, server);
  await screen.findByText('Here is a picture.');
  say(position(3), ALIVE);
  return { ...app, server, thread };
}

afterEach(() => {
  vi.useRealTimers();
});

test('a new message appears and is read out politely, the older ones are not', async () => {
  const { thread, server } = await openThread();
  expect(said()).not.toContain('The pump is loud.');
  thread.push(message(4, { text: 'It has stopped.' }));
  say(position(4));
  expect(await screen.findByText('It has stopped.')).toBeInTheDocument();
  await waitFor(() => expect(said()).toContain('Bora Kaya: It has stopped.'));
  expect(said()).not.toContain('The pump is loud.');
  expect(server.asked(MESSAGES).at(-1)).toContain('after=3');
});

test('of many new messages only the number is read out', async () => {
  const { thread } = await openThread();
  thread.push(message(4), message(5), message(6), message(7));
  say(position(7));
  await screen.findByText('Text 7');
  await waitFor(() => expect(said()).toContain('4 new messages'));
  expect(said()).not.toContain('Text 5');
});

test('a missing connection is said, and what was missed comes with it', async () => {
  const { thread } = await openThread();
  vi.useFakeTimers({ shouldAdvanceTime: true });
  interrupt();
  expect(screen.queryByText(AWAY)).not.toBeInTheDocument();
  await act(() => vi.advanceTimersByTimeAsync(5_100));
  expect(screen.getByText(AWAY)).toBeInTheDocument();
  vi.useRealTimers();

  thread.push(message(4, { text: 'You missed this.' }), message(5, { text: 'And this.' }));
  say(position(5), ALIVE);
  await waitFor(() => expect(screen.queryByText(AWAY)).not.toBeInTheDocument());
  expect(await screen.findByText('You missed this.')).toBeInTheDocument();
  expect(screen.getByText('And this.')).toBeInTheDocument();
});

test('a refused connection is tried again after a pause', async () => {
  await openThread();
  expect(FakeEventSource.instances).toHaveLength(1);
  vi.useFakeTimers({ shouldAdvanceTime: true });
  interrupt(true);
  await act(() => vi.advanceTimersByTimeAsync(15_100));
  expect(FakeEventSource.instances).toHaveLength(2);
  expect(connection().url).toBe(`/api/v1/orgs/${NORTH.id}/messages/live`);
});

const expectClosed = async () => {
  expect(await screen.findByRole('heading', { name: CLOSED })).toBeInTheDocument();
  expect(screen.queryByText('The pump is loud.')).not.toBeInTheDocument();
  expect(screen.queryByText('Bora Kaya')).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: 'Message' })).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
};

test('the end of a department takes the conversation off the open page', async () => {
  const { user } = await openThread();
  await user.type(screen.getByRole('textbox', { name: 'Message' }), 'Not sent yet');
  say({ kind: 'Closed', conversationId: DIRECT.id });
  await expectClosed();
  expect(screen.queryByDisplayValue('Not sent yet')).not.toBeInTheDocument();
});

test('a conversation that is missing after a new connection has ended too', async () => {
  await openThread();
  interrupt();
  say({ kind: 'Position', conversationId: WORKSHOP.id, lastSequence: 0, readSequence: 0 }, ALIVE);
  await expectClosed();
});

test('the end of the membership takes everything away', async () => {
  await openThread();
  say({ kind: 'Ended' });
  await expectClosed();
  expect(connection().readyState).toBe(FakeEventSource.CLOSED);
});

test('a conversation of others says no more than one that does not exist', async () => {
  await openApp(PAGE, signedIn({ [`GET ${ONE}`]: problem(404, 'not_found'), [MESSAGES]: problem(404, 'not_found') }));
  await expectClosed();
});

test('who is there is read again only while somebody is at the screen', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const { server } = await openThread();
  await waitFor(() => expect(server.asked(PEOPLE)).toHaveLength(1));
  await act(() => vi.advanceTimersByTimeAsync(PRESENCE_MS));
  await waitFor(() => expect(server.asked(PEOPLE).length).toBeGreaterThan(1));
  await act(() => vi.advanceTimersByTimeAsync(LONG_AWAY_MS));
  const before = server.asked(PEOPLE).length;
  await act(() => vi.advanceTimersByTimeAsync(LONG_AWAY_MS));
  expect(server.asked(PEOPLE)).toHaveLength(before);
  fireEvent.keyDown(window, { key: 'Shift' });
  await waitFor(() => expect(server.asked(PEOPLE)).toHaveLength(before + 1));
});

test('another tab that reads takes the number off the navigation', async () => {
  await openThread();
  const navigation = within(screen.getByRole('navigation'));
  say({ kind: 'Position', conversationId: WORKSHOP.id, lastSequence: 2, readSequence: 0 });
  expect(await navigation.findByText('2 unread')).toBeInTheDocument();
  say({ kind: 'Position', conversationId: WORKSHOP.id, lastSequence: 2, readSequence: 2 });
  await waitFor(() => expect(navigation.queryByText('2 unread')).not.toBeInTheDocument());
});

// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile, PHOTO } from '../../../test/files';
import { FakeEventSource, say } from '../../../test/live';
import { BORA, CEM, CONVERSATIONS, DIRECT, message, ONE, onMessages, SELF, THREAD, WORKSHOP } from '../../../test/messages';
import { openApp } from '../../../test/openApp';
import { account, administrator, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { screenWith } from '../../../test/screens';
import { giveMicrophone, giveSound, takeSound } from '../../../test/sound';
import { PUMP_CHECK } from '../../../test/workOrders';

const LIST = '/messages';
const PAGE = `${LIST}/${DIRECT.id}`;
const POST = `POST ${ONE}/messages`;
const FILES = `POST /orgs/${NORTH.id}/messages/files`;

const member = administrator({ permissions: WHOLE_ORGANIZATION });
const signedIn = (more: Record<string, Handler | Reply> = {}, thread = THREAD) => onMessages(new FakeApi({ 'GET /me': member }), thread).on(more);
const keysOf = (server: FakeApi) => server.calls.filter((call) => call.route === POST).map((call) => call.headers.get('Idempotency-Key'));
const thread = async () => within(await screen.findByRole('group', { name: `Conversation: ${DIRECT.name}` }));
const field = () => screen.findByRole('textbox', { name: 'Message' });

beforeEach(giveSound);
afterEach(takeSound);

test('the list says what is unread and what is muted, and the search asks the server', async () => {
  const server = signedIn();
  const { user } = await openApp(LIST, server);
  const list = within(await screen.findByRole('list', { name: 'Messages' }));
  const [direct, department] = list.getAllByRole('listitem');
  expect(direct).toHaveTextContent('Bora Kaya');
  expect(direct).toHaveTextContent('1 unread');
  expect(direct).not.toHaveTextContent('Muted');
  expect(department).toHaveTextContent('Workshop');
  expect(department).toHaveTextContent('No messages yet');
  expect(department).toHaveTextContent('Muted');
  expect(department).not.toHaveTextContent('unread');
  expect(list.getByRole('link', { name: /Bora Kaya/ })).toHaveAttribute('href', PAGE);

  await user.type(screen.getByRole('searchbox', { name: 'Search conversations' }), 'Bora');
  await waitFor(() => expect(server.asked(`GET ${CONVERSATIONS}`).at(-1)).toContain('search=Bora'));
});

test('a search without a hit can be cleared', async () => {
  const app = await openApp(`${LIST}?search=nobody`, signedIn({ [`GET ${CONVERSATIONS}`]: { items: [], total: 0 } }));
  await app.user.click(await screen.findByRole('button', { name: 'Clear the search' }));
  await waitFor(() => expect(app.address()).toBe(LIST));
  expect(screen.getByRole('searchbox', { name: 'Search conversations' })).toHaveValue('');
});

test('a wide screen shows the other conversations beside the open one, and the search stays', async () => {
  screenWith('(min-width: 64rem)');
  await openApp(`${PAGE}?search=o`, signedIn());
  await thread();
  const list = within(await screen.findByRole('list', { name: 'Messages' }));
  expect(list.getByRole('link', { current: true })).toHaveAccessibleName(/Bora Kaya/);
  expect(list.getByRole('link', { current: false })).toHaveAttribute('href', `${LIST}/${WORKSHOP.id}?search=o`);
});

test('a narrow screen shows the open conversation alone', async () => {
  await openApp(PAGE, signedIn());
  await thread();
  expect(screen.queryByRole('list', { name: 'Messages' })).not.toBeInTheDocument();
});

test('a new conversation is opened with a person or with an own department', async () => {
  const server = signedIn({ [`POST ${CONVERSATIONS}`]: DIRECT });
  const { user, address } = await openApp(LIST, server);
  await user.click(await screen.findByRole('button', { name: 'New conversation' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'New conversation' }));
  expect(dialog.queryByRole('button', { name: 'Open the conversation' })).not.toBeInTheDocument();
  await user.click(await dialog.findByRole('button', { name: /Bora Kaya/ }));
  await user.click(await dialog.findByRole('button', { name: 'Open the conversation' }));
  await waitFor(() => expect(server.sent(`POST ${CONVERSATIONS}`)).toEqual([{ personId: BORA.id }]));
  await waitFor(() => expect(address()).toBe(PAGE));
});

test('a message shows its files, who is mentioned, and the work order only to those who may see it', async () => {
  const hidden = message(4, { text: 'And this one.', work: { id: null, number: null, title: null } });
  const waiting = message(5, { text: '', files: [{ ...PHOTO, id: DIRECT.id, name: 'new.pdf', scanState: 'Waiting', hasThumbnail: false }] });
  await openApp(PAGE, signedIn({}, [...THREAD, hidden, waiting]));
  const shown = await thread();
  expect(await shown.findByText('Here is a picture.')).toBeInTheDocument();
  expect(shown.getByText('Names you')).toBeInTheDocument();
  expect(shown.getByText('Mentioned: Ada Yılmaz')).toBeInTheDocument();
  expect(shown.getByRole('link', { name: PHOTO.name })).toBeInTheDocument();
  expect(shown.queryByRole('link', { name: 'new.pdf' })).not.toBeInTheDocument();
  expect(shown.getByRole('link', { name: `${PUMP_CHECK.number} ${PUMP_CHECK.title}` })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(shown.getByText('A work order that you cannot see')).toBeInTheDocument();
});

test('being connected and being on duty are two facts', async () => {
  const { unmount } = await openApp(PAGE, signedIn());
  expect(await screen.findByText('Online')).toBeInTheDocument();
  expect(screen.getByText('Off duty')).toBeInTheDocument();
  unmount();

  const other = { ...DIRECT, name: CEM.name, personId: CEM.id };
  await openApp(PAGE, signedIn({ [`GET ${ONE}`]: other, [`GET ${ONE}/people`]: { items: [SELF, CEM], total: 2 } }));
  expect(await screen.findByText(/^Offline, last seen: /)).toBeInTheDocument();
  expect(screen.getByText('On duty')).toBeInTheDocument();
});

test('a department names its people only when somebody asks', async () => {
  const server = signedIn({ [`GET ${ONE}`]: { ...DIRECT, kind: 'Department', personId: null, departmentId: WORKSHOP.departmentId } });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'People in this conversation' }));
  const people = within(await screen.findByRole('list', { name: 'People in this conversation' }));
  expect(people.getAllByRole('listitem')).toHaveLength(2);
  expect(people.getByText('No work schedule')).toBeInTheDocument();
});

test('what was new when the page opened has a mark, and the server learns how far the person has read', async () => {
  const server = signedIn();
  await openApp(PAGE, server);
  const shown = await thread();
  expect(await shown.findByText('New messages')).toBeInTheDocument();
  await waitFor(() => expect(server.sent(`PUT ${ONE}/read`)).toEqual([{ sequence: 3 }]));
  expect(shown.getByText('New messages')).toBeInTheDocument();
});

test('older messages come at a press and are not read out', async () => {
  const server = signedIn({
    [`GET ${ONE}/messages`]: (_body, _path, query) => (query?.has('before')
      ? { items: [message(1), message(2)], lastSequence: 4, hasMore: false }
      : { items: [message(3), message(4)], lastSequence: 4, hasMore: true }),
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Show older messages' }));
  const shown = await thread();
  await shown.findByText('Text 1');
  expect(shown.getAllByText(/^Text \d$/).map((text) => text.textContent)).toEqual(['Text 1', 'Text 2', 'Text 3', 'Text 4']);
  expect(server.asked(`GET ${ONE}/messages`)).toContain('before=3');
  expect(screen.queryByRole('button', { name: 'Show older messages' })).not.toBeInTheDocument();
  expect(screen.getAllByText(/Text 1/)).toHaveLength(1);
});

test('a message goes from "Sending" to "Sent"', async () => {
  let arrive: () => void = () => undefined;
  const server = signedIn();
  const usual = { ...message(4, { text: 'On my way.', isOwn: true }) };
  const all = [...THREAD];
  server.on({
    [POST]: () => new Promise<Reply>((resolve) => {
      arrive = () => {
        all.push(usual);
        resolve(usual);
      };
    }),
    [`GET ${ONE}/messages`]: () => ({ items: all, lastSequence: all.length, hasMore: false }),
  });
  const { user } = await openApp(PAGE, server);
  const text = await field();
  await user.type(text, 'On my way.');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  const shown = await thread();
  expect(await shown.findByText('Sending')).toBeInTheDocument();
  expect(text).toHaveValue('');
  expect(text).toHaveFocus();
  arrive();
  await waitFor(() => expect(shown.queryByText('Sending')).not.toBeInTheDocument());
  expect(shown.getAllByText('On my way.')).toHaveLength(1);
  expect(shown.getAllByText('Sent')).toHaveLength(2);
  expect(server.sent(POST)).toEqual([{ text: 'On my way.', mentions: [], fileIds: [], workOrderId: null }]);
});

test('a message that did not arrive is sent again with the same key', async () => {
  let tries = 0;
  const server = signedIn();
  server.on({ [POST]: () => (++tries === 1 ? problem(503, 'server.unavailable') : problem(409, 'idempotency.replayed')) });
  const { user } = await openApp(PAGE, server);
  await user.type(await field(), 'Is it off?');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  const shown = await thread();
  expect(await shown.findByText('Not sent')).toBeInTheDocument();
  await expectAlert('Trying again does not send it twice.');
  expect(shown.queryByRole('button', { name: 'Change the message' })).not.toBeInTheDocument();
  // Taking it away asks first, because the message may be lost by one wrong touch.
  await user.click(shown.getByRole('button', { name: 'Remove the message' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText('The message may have arrived all the same. Remove it from this page?')).toBeInTheDocument();
  await user.click(question.getByRole('button', { name: 'Cancel' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  await user.click(shown.getByRole('button', { name: 'Try again' }));
  await waitFor(() => expect(keysOf(server)).toHaveLength(2));
  await waitFor(() => expect(shown.queryByText('Is it off?')).not.toBeInTheDocument());
  const [first, second] = keysOf(server);
  expect(first).toBeTruthy();
  expect(second).toBe(first);
});

test('a refused message goes back into the field, and its next form has a new key', async () => {
  const server = signedIn({ [POST]: problem(422, 'message.wrong_mention') });
  const { user } = await openApp(PAGE, server);
  await user.type(await field(), 'Hello');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  const shown = await thread();
  await user.click(await shown.findByRole('button', { name: 'Change the message' }));
  expect(await field()).toHaveValue('Hello');
  expect(await field()).toHaveFocus();
  expect(shown.queryByText('Not sent')).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Send' }));
  await shown.findByText('Not sent');
  const [first, second] = keysOf(server);
  expect(second).not.toBe(first);
});

test('an empty message is not sent', async () => {
  const server = signedIn();
  const { user } = await openApp(PAGE, server);
  await field();
  await user.click(screen.getByRole('button', { name: 'Send' }));
  await waitFor(async () => expect(await field()).toBeInvalid());
  expect(screen.getAllByText('Write something or add a file.')).not.toHaveLength(0);
  expect(server.sent(POST)).toEqual([]);
});

test('mentions, files and a work order go with a message, and a file can be taken away again', async () => {
  const uploaded = { ...PHOTO, id: DIRECT.id, name: 'seal.jpg', scanState: 'Waiting' };
  const server = signedIn({
    [FILES]: uploaded, [`DELETE /orgs/${NORTH.id}/files/${uploaded.id}`]: undefined,
    [`GET /orgs/${NORTH.id}/work-orders`]: { items: [PUMP_CHECK], total: 1 },
  });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Mention people' }));
  await user.click(await screen.findByRole('button', { name: /Bora Kaya/ }));
  expect(await screen.findByRole('button', { name: '1 person mentioned' })).toBeInTheDocument();
  // Whoever writes cannot mention themselves.
  expect(screen.queryByRole('button', { name: 'Add Ada Yılmaz' })).not.toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Add files or a recording' }));
  await user.upload(screen.getByLabelText(/^Photo, document or sound/, { selector: 'input[type=file]' }), chosenFile('seal.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(await screen.findByRole('button', { name: '1 file added' })).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Remove seal.jpg' }));
  expect(await screen.findByRole('button', { name: 'Add files or a recording' })).toBeInTheDocument();
  await user.upload(screen.getByLabelText(/^Photo, document or sound/, { selector: 'input[type=file]' }), chosenFile('seal.jpg', 'image/jpeg'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  await screen.findByRole('button', { name: '1 file added' });

  await user.click(screen.getByRole('button', { name: 'Send' }));
  await waitFor(() => expect(server.sent(POST)).toEqual([{ text: '', mentions: [BORA.id], fileIds: [uploaded.id], workOrderId: null }]));
});

test('a muted conversation is told to the server', async () => {
  const server = signedIn();
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('switch', { name: 'Mute this conversation' }));
  await waitFor(() => expect(server.sent(`PUT ${ONE}/mute`)).toEqual([{ isMuted: true }]));
});

test('nobody writes to a person who has left', async () => {
  await openApp(PAGE, signedIn({ [`GET ${ONE}`]: { ...DIRECT, canWrite: false } }));
  expect(await screen.findByRole('heading', { name: 'Nobody reads here any more' })).toBeInTheDocument();
  expect(screen.getByText('The pump is loud.')).toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: 'Message' })).not.toBeInTheDocument();
});

test('a recording asks for the microphone only when it begins, and can be heard and thrown away before it is added', async () => {
  const getUserMedia = giveMicrophone();
  const server = signedIn({ [FILES]: { ...PHOTO, id: DIRECT.id, name: 'recording.m4a', contentType: 'audio/mp4', hasThumbnail: false } });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add files or a recording' }));
  expect(getUserMedia).not.toHaveBeenCalled();
  const record = async () => {
    await user.click(await screen.findByRole('button', { name: 'Record sound' }));
    await user.click(await screen.findByRole('button', { name: 'Stop the recording' }));
    expect(await screen.findByText('Your recording')).toBeInTheDocument();
  };
  await record();
  expect(server.sent(FILES)).toEqual([]);
  // The name of a recording begins with its time.
  const listen = /^Listen to \d+-recording\.m4a$/;
  await user.click(screen.getByRole('button', { name: listen }));
  await user.click(await screen.findByRole('button', { name: /^Stop playing \d+-recording\.m4a$/ }));
  expect(await screen.findByRole('button', { name: listen })).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Throw it away' }));
  expect(screen.queryByText('Your recording')).not.toBeInTheDocument();
  expect(server.sent(FILES)).toEqual([]);
  await record();
  // A message does not go without the recording that waits beside it.
  const sending = screen.getByRole('button', { name: 'Send' });
  expect(sending).toHaveAttribute('aria-disabled', 'true');
  expect(screen.getByText(/^Your recording is not part of the message yet/)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Add to the message' }));
  await waitFor(() => expect(server.sent(FILES)).toEqual([{ type: 'audio/mp4', text: 'hum' }]));
  expect(await screen.findByRole('button', { name: '1 file added' })).toBeInTheDocument();
  await waitFor(() => expect(sending).not.toHaveAttribute('aria-disabled', 'true'));
});

test('a sound in a message is loaded and played only at a press', async () => {
  const sound = { ...PHOTO, id: WORKSHOP.id, name: 'hum.m4a', contentType: 'audio/mp4', hasThumbnail: false };
  const content = `GET /orgs/${NORTH.id}/files/${sound.id}/content`;
  const server = signedIn({ [content]: () => new Response('hum') }, [message(1, { files: [sound] })]);
  const { user } = await openApp(PAGE, server);
  const listen = await screen.findByRole('button', { name: 'Listen to hum.m4a' });
  expect(server.sent(content)).toHaveLength(0);
  await user.click(listen);
  expect(await screen.findByRole('button', { name: 'Stop playing hum.m4a' })).toBeInTheDocument();

  vi.spyOn(HTMLMediaElement.prototype, 'play').mockRejectedValue(new DOMException('No codec', 'NotSupportedError'));
  await user.click(screen.getByRole('button', { name: 'Stop playing hum.m4a' }));
  await user.click(await screen.findByRole('button', { name: 'Listen to hum.m4a' }));
  await expectAlert('The sound did not start.');
  expect(server.sent(content)).toHaveLength(1);
});

test('without a microphone the rest works', async () => {
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true, value: { getUserMedia: () => Promise.reject(new DOMException('Refused', 'NotAllowedError')) },
  });
  vi.stubGlobal('MediaRecorder', { isTypeSupported: () => true });
  const server = signedIn();
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Add files or a recording' }));
  await user.click(screen.getByRole('button', { name: 'Record sound' }));
  await expectAlert('The browser may not use the microphone.');
  await user.type(await field(), 'I write instead.');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  await waitFor(() => expect(server.sent(POST)).toHaveLength(1));
});

test('a browser that cannot record says so and still takes a sound file', async () => {
  const { user } = await openApp(PAGE, signedIn());
  await user.click(await screen.findByRole('button', { name: 'Add files or a recording' }));
  expect(screen.getByText('This browser cannot record sound. You can add a sound file.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Upload' })).toBeInTheDocument();
});

test('whoever may not see work has neither the entry nor a live connection', async () => {
  await openApp('/profile', new FakeApi({ 'GET /me': account() }));
  await screen.findByRole('heading', { level: 1 });
  expect(screen.queryByRole('link', { name: /^Messages/ })).not.toBeInTheDocument();
  expect(FakeEventSource.instances).toEqual([]);
});

test('the navigation counts what is unread', async () => {
  await openApp(LIST, signedIn());
  await screen.findByRole('list', { name: 'Messages' });
  say(
    { kind: 'Position', conversationId: DIRECT.id, lastSequence: 5, readSequence: 2 },
    { kind: 'Position', conversationId: WORKSHOP.id, lastSequence: 4, readSequence: 3 },
    { kind: 'Alive' },
  );
  const navigation = within(screen.getByRole('navigation'));
  expect(await navigation.findByText('4 unread')).toBeInTheDocument();
});

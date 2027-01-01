// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { GUEST_CODE, GUEST_PLACE, GUEST_POS, GUEST_RECEIPT, GUEST_RIDE, GUEST_STATUS, TRACKING_KEY } from '../../../test/guests';
import { openApp } from '../../../test/openApp';
import { typeOver, typeOverAndLeave } from '../../../test/queries';
import { DEVICE, FAULT_TYPE, form, NEEDED_ON, NO_POWER, READER_PHOTO, SHELF } from '../../../test/requestCatalog';

const NEW = `/guest/requests/new#code=${GUEST_CODE}`;
const STATUS = `/guest/requests/status#key=${TRACKING_KEY}`;
const PREVIEW = 'POST /guest/requests/preview';
const PHOTOS = 'POST /guest/requests/photos';
const CREATE = 'POST /guest/requests';
const READ = 'POST /guest/requests/status';
const SEND = 'Send the request';
const UPLOADED = ['photo-1', 'photo-2'];

/** Nobody is signed in: that is how the server of the tests answers by itself. */
function guest(more: Record<string, Handler | Reply> = {}) {
  let uploads = 0;
  return new FakeApi({
    [PREVIEW]: () => GUEST_PLACE,
    [PHOTOS]: () => ({ id: UPLOADED[uploads++ % UPLOADED.length], name: 'reader.png', size: 6 }),
    [CREATE]: () => Response.json(GUEST_RECEIPT, { status: 201 }),
    ...more,
  });
}

type App = Awaited<ReturnType<typeof openApp>>;

const press = ({ user }: App, name: string) => user.click(screen.getByRole('button', { name }));
const box = (name: RegExp) => screen.findByRole('textbox', { name });

async function choose({ user }: App, title: string) {
  await user.click(within(await screen.findByRole('list', { name: 'Services' })).getByRole('button', { name: new RegExp(title) }));
  await screen.findByRole('heading', { name: title });
}

async function fill(app: App) {
  await choose(app, GUEST_POS.title);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await app.user.type(await box(/^Device number/), 'POS-17');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
}

async function check(app: App) {
  await press(app, 'Continue');
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Check your request' })).toHaveFocus());
}

const canSend = () => waitFor(() => expect(screen.getByRole('button', { name: SEND })).not.toHaveAttribute('aria-disabled'));

test('a guest sends a request without an account and keeps the address of its state', async () => {
  const server = guest();
  const app = await openApp(NEW, server);
  expect(await screen.findByText('North')).toBeInTheDocument();
  await fill(app);
  await check(app);
  expect(screen.getByText('POS-17')).toBeInTheDocument();
  await press(app, SEND);
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Your request has arrived' })).toHaveFocus());
  const address = `/guest/requests/status#key=${TRACKING_KEY}`;
  expect(screen.getByRole('textbox', { name: 'Address of your request' })).toHaveValue(new URL(address, window.location.origin).href);
  expect(screen.getByRole('link', { name: 'See the state' })).toHaveAttribute('href', address);
  expect(server.sent(PREVIEW)).toEqual([{ code: GUEST_CODE }]);
  expect(server.sent(CREATE)).toEqual([{
    code: GUEST_CODE,
    sendKey: expect.stringMatching(/^[0-9a-f]{64}$/) as string,
    definitionVersionId: GUEST_POS.versionId,
    title: GUEST_POS.title,
    description: 'It stays dark.',
    answers: [{ fieldId: DEVICE.id, text: 'POS-17' }, { fieldId: FAULT_TYPE.id, optionIds: [NO_POWER.id] }],
    photoIds: [],
  }]);
});

test('a try without an answer is repeated as it is, with the same key and without a second photo', async () => {
  let tries = 0;
  const server = guest({
    [CREATE]: () => {
      if (++tries === 1) {
        throw new TypeError('The connection is gone');
      }

      return Response.json(GUEST_RECEIPT, { status: 201 });
    },
  });
  const app = await openApp(NEW, server);
  await fill(app);
  await app.user.upload(screen.getByLabelText(/^Photo of the reader/, { selector: 'input[type=file]' }), chosenFile('reader.png', 'image/png'));
  await app.user.upload(screen.getByLabelText(/^Photos/, { selector: 'input[type=file]' }), chosenFile('counter.png', 'image/png'));
  await check(app);
  await press(app, SEND);
  expect(await screen.findByText(/^No answer came back/)).toBeInTheDocument();
  // The first try may have arrived. A changed request with its key would be refused.
  expect(screen.getByRole('button', { name: 'Change something' })).toHaveAttribute('aria-disabled', 'true');
  await canSend();
  await press(app, SEND);
  await screen.findByRole('heading', { name: 'Your request has arrived' });

  const [first, second] = server.sent(CREATE);
  expect(first).toMatchObject({ photoIds: ['photo-2'], answers: expect.arrayContaining([{ fieldId: READER_PHOTO.id, fileId: 'photo-1' }]) as unknown });
  expect(second).toEqual(first);
  expect(server.asked(PHOTOS)).toEqual(['name=reader.png', 'name=counter.png']);
  const { sendKey } = first as { sendKey: string };
  for (const { headers } of server.calls.filter(({ route }) => route === PHOTOS)) {
    expect([headers.get('X-Guest-Code'), headers.get('X-Guest-Send-Key')]).toEqual([GUEST_CODE, sendKey]);
  }

  // Another request is another one, also for the server.
  await press(app, 'Send another request');
  // The address of the first one is not kept yet, so the page asks.
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Send another request' }));
  await fill(app);
  await check(app);
  expect(screen.getByRole('button', { name: 'Change something' })).not.toHaveAttribute('aria-disabled');
  await press(app, SEND);
  await screen.findByRole('heading', { name: 'Your request has arrived' });
  expect(server.sent(CREATE)).toHaveLength(3);
  expect(server.sent(CREATE)[2]).not.toMatchObject({ sendKey });

  // This time the address is copied, so there is nothing to ask.
  await press(app, 'Copy the address');
  expect(await screen.findByText('The address is copied.')).toBeInTheDocument();
  await press(app, 'Send another request');
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
  expect(await screen.findByRole('heading', { name: 'What do you need?' })).toBeInTheDocument();
});

test('missing entries and refused fields lead to the first wrong field', async () => {
  const server = guest({ [CREATE]: () => problem(400, 'validation', { errors: { title: ['too_long'] } }) });
  const app = await openApp(NEW, server);
  await choose(app, GUEST_POS.title);
  await press(app, 'Continue');
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Description/ })).toHaveFocus());
  expect(server.sent(CREATE)).toEqual([]);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  await app.user.type(await box(/^Device number/), 'POS-17');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await check(app);
  await press(app, SEND);
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Subject/ })).toHaveFocus());
  expect(screen.getByRole('textbox', { name: /^Subject/ })).toBeInvalid();
  expect(await box(/^Description/)).toHaveValue('It stays dark.');
});

test('a text that is no day stops the form, so the day before it is not sent', async () => {
  const server = guest({ [PREVIEW]: () => ({ ...GUEST_PLACE, services: [{ ...GUEST_POS, definition: form('Device', NEEDED_ON) }] }) });
  const app = await openApp(NEW, server);
  await choose(app, GUEST_POS.title);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  const day = await screen.findByLabelText<HTMLInputElement>(/^Needed on/);
  await typeOver(app.user, day, '2027-01-20');
  await typeOver(app.user, day, 'no day');
  await press(app, 'Continue');
  await waitFor(() => expect(day).toHaveAccessibleDescription(/Check this value\./));
  expect(day).toBeInvalid();
  expect(screen.queryByRole('heading', { name: 'Check your request' })).not.toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  await typeOver(app.user, day, '2027-01-21');
  await check(app);
  await press(app, SEND);
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ answers: [{ fieldId: NEEDED_ON.id, date: '2027-01-21' }] })]));
});

test('a text that is no number stops the form, so the number before it is not sent', async () => {
  const server = guest({ [PREVIEW]: () => ({ ...GUEST_PLACE, services: [{ ...GUEST_POS, definition: form('Device', SHELF) }] }) });
  const app = await openApp(NEW, server);
  await choose(app, GUEST_POS.title);
  await app.user.type(await box(/^Description/), 'It stays dark.');
  const shelf = await screen.findByRole<HTMLInputElement>('spinbutton', { name: /^Shelf/ });
  await typeOverAndLeave(app.user, shelf, '4');
  await typeOverAndLeave(app.user, shelf, 'many');
  await press(app, 'Continue');
  await waitFor(() => expect(shelf).toHaveAccessibleDescription(/Check this value\./));
  expect(shelf).toBeInvalid();
  expect(screen.queryByRole('heading', { name: 'Check your request' })).not.toBeInTheDocument();
  expect(server.sent(CREATE)).toEqual([]);

  await typeOverAndLeave(app.user, shelf, '5');
  await check(app);
  await press(app, SEND);
  await waitFor(() => expect(server.sent(CREATE)).toEqual([expect.objectContaining({ answers: [{ fieldId: SHELF.id, number: 5 }] })]));
});

test('a form that has changed is explained, and the answers that still fit are kept', async () => {
  const server = guest();
  const app = await openApp(NEW, server);
  await fill(app);
  await check(app);
  // Another service may have the same title, and this one a new title.
  const other = { ...GUEST_RIDE, title: GUEST_POS.title };
  const next = { ...GUEST_POS, versionId: 'next', title: 'Reader at the till', definition: form('Device', DEVICE, { ...FAULT_TYPE, id: 'cause', label: 'Cause' }) };
  server.on({
    [PREVIEW]: () => ({ ...GUEST_PLACE, services: [other, next] }),
    [CREATE]: () => problem(422, 'work_order.wrong_target', { errors: { definitionVersionId: ['not_supported'] } }),
  });
  await press(app, SEND);
  await expectAlert('This form has changed in the meantime.');
  await expectAlert('Not taken over: Fault type');
  expect(await box(/^Device number/)).toHaveValue('POS-17');
  expect(await box(/^Description/)).toHaveValue('It stays dark.');
  await app.user.click(screen.getByRole('radio', { name: NO_POWER.label }));
  await check(app);
  server.on({ [CREATE]: () => Response.json(GUEST_RECEIPT, { status: 201 }) });
  await press(app, SEND);
  await screen.findByRole('heading', { name: 'Your request has arrived' });
  expect(server.sent(CREATE).at(-1)).toMatchObject({ definitionVersionId: 'next' });
});

test('a service that the link does not offer any more leads back to the choice', async () => {
  const server = guest();
  const app = await openApp(NEW, server);
  await fill(app);
  await check(app);
  server.on({
    [PREVIEW]: () => ({ ...GUEST_PLACE, services: [GUEST_RIDE] }),
    [CREATE]: () => problem(422, 'work_order.wrong_target', { errors: { definitionVersionId: ['not_supported'] } }),
  });
  await press(app, SEND);
  await expectAlert('This service is no longer offered here.');
  await waitFor(() => expect(screen.getByRole('heading', { name: 'What do you need?' })).toHaveFocus());
  await choose(app, GUEST_RIDE.title);
});

test('a withdrawn link says so and opens no form', async () => {
  const server = guest({ [PREVIEW]: () => problem(400, 'guest.invalid') });
  await openApp(NEW, server);
  await expectAlert('This link is not valid any more. Ask the organization for a new one.');
  expect(screen.queryByRole('list', { name: 'Services' })).toBeNull();
});

test('an address without its code or key says so and asks nothing', async () => {
  const server = guest();
  const view = await openApp('/guest/requests/new', server);
  expect(await screen.findByText('This link is not complete. Scan the QR code or open the link again.')).toBeInTheDocument();
  view.unmount();
  await openApp('/guest/requests/status', server);
  expect(await screen.findByText('This address is not complete. Open the address that you kept.')).toBeInTheDocument();
  expect([...server.sent(PREVIEW), ...server.sent(READ)]).toEqual([]);
});

test('the language changes without an account, and what was typed stays', async () => {
  const server = guest();
  const app = await openApp(NEW, server);
  await fill(app);
  await app.user.click(screen.getByRole('combobox', { name: 'Language' }));
  await app.user.click(await screen.findByRole('option', { name: 'Deutsch', hidden: true }));
  expect(await screen.findByRole('heading', { level: 1, name: 'Meldung senden' })).toBeInTheDocument();
  expect(await box(/^Device number/)).toHaveValue('POS-17');
  expect(server.sent('PUT /profile/language')).toEqual([]);
  expect(server.sent(PREVIEW)).toHaveLength(1);
});

test('the kept address shows the state and the own words', async () => {
  const server = guest({ [READ]: () => GUEST_STATUS });
  await openApp(STATUS, server);
  expect(await screen.findByText('In progress')).toBeInTheDocument();
  expect(screen.getByText(GUEST_STATUS.title)).toBeInTheDocument();
  expect(screen.getByText(GUEST_STATUS.description)).toBeInTheDocument();
  expect(server.sent(READ)).toEqual([{ key: TRACKING_KEY }]);
});

test('an unknown key opens nothing', async () => {
  await openApp(STATUS, guest({ [READ]: () => problem(404, 'guest.unknown') }));
  await expectAlert('There is no request with this key. Check the address that you kept.');
});

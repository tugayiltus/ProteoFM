// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';

const PROFILE = { displayName: 'Ada Yılmaz', email: 'ada@north.test', locale: null, timeZone: null, version: 3 };
const READ = 'GET /profile/phone';
const CHANGE = 'PUT /profile/phone';
const CONFIRM = 'POST /profile/phone/confirm';
const REMOVE = 'DELETE /profile/phone';
const PHONE = '+442079460001';
const DIGITS = '482913';
const SENT = `A code is on its way to ${PHONE}. If none arrives, try again later.`;

const EMPTY = { isAvailable: true, number: null, isConfirmed: false };
const OPEN = { isAvailable: true, number: PHONE, isConfirmed: false };
const CONFIRMED = { ...OPEN, isConfirmed: true };

const profile = (more: Record<string, Handler | Reply>) =>
  new FakeApi({ 'GET /me': account(), 'GET /profile': PROFILE, ...more });

const group = () => screen.findByRole('textbox', { name: /^Phone number/ });
const codeField = () => screen.findByRole('textbox', { name: /^Code from the text message/ });

test('without text messages the profile has no phone number', async () => {
  const server = profile({});
  await openApp('/profile', server);
  await screen.findByRole('textbox', { name: /^Name/ });
  await waitFor(() => expect(server.asked(READ)).toHaveLength(1));
  expect(screen.queryByRole('textbox', { name: /^Phone number/ })).toBeNull();
});

test('a number is confirmed with the code that was sent to it', async () => {
  const server = profile({ [READ]: () => EMPTY, [CHANGE]: () => OPEN, [CONFIRM]: () => CONFIRMED });
  const app = await openApp('/profile', server);
  await app.user.type(await group(), ' +44 20 7946 0001 ');
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  await app.user.type(await codeField(), ` ${DIGITS} `);
  expect(screen.getByText('Not confirmed yet')).toBeInTheDocument();
  expect(screen.getByText(SENT)).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Confirm the number' }));
  expect(await screen.findByText('Your phone number is confirmed.')).toBeInTheDocument();
  expect(screen.getByText('Confirmed')).toBeInTheDocument();
  expect(screen.queryByText(SENT)).toBeNull();
  expect(await group()).toHaveValue(PHONE);
  expect(server.sent(CHANGE)).toEqual([{ phone: '+44 20 7946 0001' }]);
  expect(server.sent(CONFIRM)).toEqual([{ code: DIGITS }]);
});

test('an old code is refused, and another one goes to the same number', async () => {
  const server = profile({ [READ]: () => OPEN, [CHANGE]: () => OPEN, [CONFIRM]: () => problem(400, 'phone.code_invalid') });
  const app = await openApp('/profile', server);
  await app.user.type(await codeField(), DIGITS);
  await app.user.click(screen.getByRole('button', { name: 'Confirm the number' }));
  await expectAlert('This code is not valid any more. Enter the newest one, or ask for another.');
  await app.user.click(screen.getByRole('button', { name: 'Send another code' }));
  expect(await screen.findByText(SENT)).toBeInTheDocument();
  expect(server.sent(CHANGE)).toEqual([{ phone: PHONE }]);
  expect(screen.queryByText('This code is not valid any more. Enter the newest one, or ask for another.')).toBeNull();
});

test('a refused repetition does not say that a code was sent', async () => {
  const server = profile({ [READ]: () => EMPTY, [CHANGE]: () => OPEN });
  const app = await openApp('/profile', server);
  await app.user.type(await group(), PHONE);
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  expect(await screen.findByText(SENT)).toBeInTheDocument();
  server.on({ [CHANGE]: () => problem(409, 'phone.too_soon') });
  await app.user.click(screen.getByRole('button', { name: 'Send another code' }));
  await expectAlert('A message was sent a moment ago. Wait one minute before you ask for another.');
  expect(screen.queryByText(SENT)).toBeNull();
});

test('the error of a number goes away when another one is typed', async () => {
  const app = await openApp('/profile', profile({ [READ]: () => EMPTY, [CHANGE]: () => problem(409, 'phone.limit') }));
  await app.user.type(await group(), PHONE);
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  await expectAlert('No more text messages can be sent for now. Try again tomorrow.');
  await app.user.type(await group(), '9');
  expect(screen.queryByText(/^No more text messages/)).toBeNull();
});

test('a number without its country is explained at its field', async () => {
  const refusal = problem(400, 'validation.failed', { errors: { phone: ['phone_number'] } });
  const app = await openApp('/profile', profile({ [READ]: () => EMPTY, [CHANGE]: () => refusal }));
  await app.user.type(await group(), '020 7946 0001');
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  expect(await screen.findByText('Start with the country, such as +44 20 7946 0000.')).toBeInTheDocument();
  expect(await group()).toBeInvalid();
});

test('the number is removed after a question, also when text messages are off now', async () => {
  const server = profile({
    [READ]: () => ({ ...CONFIRMED, isAvailable: false }),
    [REMOVE]: () => ({ ...EMPTY, isAvailable: false }),
  });
  const app = await openApp('/profile', server);
  expect(await group()).toHaveValue(PHONE);
  expect(screen.queryByRole('button', { name: 'Change the number' })).toBeNull();
  await app.user.click(screen.getByRole('button', { name: 'Remove the number' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText('The number is deleted from your profile.')).toBeInTheDocument();
  expect(server.sent(REMOVE)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Remove the number' }));
  await waitFor(() => expect(screen.queryByRole('textbox', { name: /^Phone number/ })).toBeNull());
  expect(server.sent(REMOVE)).toHaveLength(1);
});

test('another number takes the place of the confirmed one and needs a code again', async () => {
  const other = '+442079460003';
  const server = profile({ [READ]: () => CONFIRMED, [CHANGE]: () => ({ ...OPEN, number: other }) });
  const app = await openApp('/profile', server);
  await app.user.click(await screen.findByRole('button', { name: 'Change the number' }));
  await app.user.click(screen.getByRole('button', { name: 'Cancel' }));
  expect(await group()).toHaveValue(PHONE);
  await app.user.click(screen.getByRole('button', { name: 'Change the number' }));
  await app.user.type(await group(), other);
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  await codeField();
  expect(await group()).toHaveValue(other);
  expect(screen.getByText('Not confirmed yet')).toBeInTheDocument();
});

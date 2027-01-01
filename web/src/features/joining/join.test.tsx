// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CREATED, GUL, LINK_CODE, LINKS, OPEN_LINK, PROOF_CODE, REQUESTS } from '../../../test/joining';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const REQUEST_ROOT = `/orgs/${NORTH.id}/join-requests`;
const LINK_ROOT = `/orgs/${NORTH.id}/join-links`;
const REQUEST_LIST = `GET ${REQUEST_ROOT}`;
const LINK_LIST = `GET ${LINK_ROOT}`;
const ADD_LINK = `POST ${LINK_ROOT}`;
const PREVIEW = 'POST /join/preview';
const MAIL = 'POST /join/account';
const ASK = 'POST /join/request';
const PHONE_CODE = 'POST /join/phone-code';
const SENT = 'A code is on its way to +44 20 7946 0002. If none arrives, try again later.';
const DIGITS = '482913';
/** Long enough for a request that starts at once to reach the server of the test. */
const SETTLE_MS = 200;
const VISITOR = { 'GET /me': problem(401, 'auth.required') };
const JOIN = `/join#code=${LINK_CODE}`;
const PROVEN = `/join/request#code=${PROOF_CODE}`;
const ASKED = 'Your request was sent. You get an email when an administrator approves it.';

const preview = (hasAccount: boolean | null, offersPhone = false) => ({
  [PREVIEW]: () => ({ organization: 'North', facility: 'Main site', hasAccount, offersPhone }),
});

function person(facilityIds: string[] | null) {
  const permissions: Permission[] = ['AssignRoles', 'ViewLocations'];
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

function administration(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [REQUEST_LIST]: () => ({ items: REQUESTS, total: REQUESTS.length }),
    [LINK_LIST]: () => ({ items: LINKS, total: LINKS.length }),
    ...more,
  });
}

test('a guest sees where the link leads and gets a link by email', async () => {
  const server = new FakeApi({ ...VISITOR, ...preview(null), [MAIL]: () => undefined });
  const app = await openApp(JOIN, server);
  expect(await screen.findByText('You are asking to join North at the site Main site. An administrator decides.')).toBeInTheDocument();
  await app.user.type(await screen.findByRole('textbox', { name: /^Email address/ }), ' gul@mail.test ');
  await app.user.click(screen.getByRole('button', { name: 'Send me the link' }));
  expect(await screen.findByText('If this address can be used, an email with a link is on its way to it.')).toBeInTheDocument();
  expect(server.sent(PREVIEW)).toEqual([{ code: LINK_CODE }]);
  expect(server.sent(MAIL)).toEqual([{ code: LINK_CODE, email: 'gul@mail.test', language: 'en' }]);
});

test('a guest with an account signs in first, and the code stays behind the #', async () => {
  await openApp(JOIN, new FakeApi({ ...VISITOR, ...preview(null) }));
  expect(await screen.findByRole('link', { name: 'I already have an account' }))
    .toHaveAttribute('href', `/sign-in?next=%2Fjoin#code=${LINK_CODE}`);
});

test('a signed-in person asks directly', async () => {
  const server = new FakeApi({ 'GET /me': account(), ...preview(null), [ASK]: () => undefined });
  const app = await openApp(JOIN, server);
  expect(await screen.findByText(`You are signed in as ${account().user.email}. Do you want to join with this account?`)).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  expect(await screen.findByText(ASKED)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Ask to join' })).toBeNull();
  expect(server.sent(ASK)).toEqual([{ code: LINK_CODE, displayName: null, password: null }]);
});

test('a refusal is told, and the person can still sign out', async () => {
  const server = new FakeApi({ 'GET /me': account(), ...preview(null), [ASK]: () => problem(409, 'join.pending') });
  const app = await openApp(JOIN, server);
  await app.user.click(await screen.findByRole('button', { name: 'Ask to join' }));
  await expectAlert('You have already asked to join. An administrator will decide.');
  expect(screen.getByRole('button', { name: 'Sign out' })).toBeInTheDocument();
});

test.each(['/join', '/join/request'])('%s without a code or with an old one says so', async (path) => {
  const server = new FakeApi({ ...VISITOR, [PREVIEW]: () => problem(400, 'join.invalid') });
  const view = await openApp(path, server);
  expect(await screen.findByText('This link is not complete. Scan the QR code or open the link again.')).toBeInTheDocument();
  expect(server.sent(PREVIEW)).toEqual([]);
  view.unmount();
  await openApp(`${path}#code=${LINK_CODE}`, server);
  await expectAlert('This link is not valid any more. Ask for a new one.');
});

test('a new person gives a name and a password after the email', async () => {
  const server = new FakeApi({ ...VISITOR, ...preview(false), [ASK]: () => undefined });
  const app = await openApp(PROVEN, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Your name/ }), ' Gül Kaya ');
  await app.user.type(screen.getByLabelText(/^Password/), 'a new long password');
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  expect(await screen.findByText(ASKED)).toBeInTheDocument();
  expect(server.sent(ASK)).toEqual([{ code: PROOF_CODE, displayName: 'Gül Kaya', password: 'a new long password' }]);
});

test('a person with an account only sends the request after the email', async () => {
  const server = new FakeApi({ ...VISITOR, ...preview(true), [ASK]: () => undefined });
  const app = await openApp(PROVEN, server);
  await app.user.click(await screen.findByRole('button', { name: 'Ask to join' }));
  expect(await screen.findByText(ASKED)).toBeInTheDocument();
  expect(screen.queryByLabelText(/^Password/)).toBeNull();
  expect(server.sent(ASK)).toEqual([{ code: PROOF_CODE, displayName: null, password: null }]);
});

test('coming back to the page after the request does not check the code again, which may be used up', async () => {
  const server = new FakeApi({ 'GET /me': account(), ...preview(null), [ASK]: () => undefined });
  const app = await openApp(JOIN, server);
  await app.user.click(await screen.findByRole('button', { name: 'Ask to join' }));
  await screen.findByText(ASKED);
  window.dispatchEvent(new Event('visibilitychange'));
  await new Promise((resolve) => setTimeout(resolve, SETTLE_MS));
  expect(server.sent(PREVIEW)).toHaveLength(1);
});

test('the administrator sees who asks for what, and the filters go to the server', async () => {
  const server = administration();
  await openApp('/admin/join-requests?status=Pending&search=mail', server);
  const gul = await rowOf('gul@mail.test');
  expect(gul.getByText('Gül Kaya')).toBeInTheDocument();
  expect(gul.getByText('+442079460002')).toBeInTheDocument();
  expect(gul.getByText('Waiting')).toBeInTheDocument();
  expect(await gul.findByText('Technician: Main site')).toBeInTheDocument();
  expect((await rowOf('hakan@mail.test')).queryByRole('button')).toBeNull();
  expect(server.asked(REQUEST_LIST)).toEqual(['search=mail&status=Pending&page=1&pageSize=25']);
});

test.each([
  ['Approve', 'approve', 'Gül Kaya gets the role Technician in Main site.', 'Gül Kaya is a member now.'],
  ['Reject', 'reject', 'Gül Kaya does not become a member. This cannot be undone.', 'The request of Gül Kaya is rejected.'],
])('%s asks first and then tells the result', async (action, path, question, result) => {
  const route = `POST ${REQUEST_ROOT}/${GUL.id}/${path}`;
  const server = administration({ [route]: () => ({ ...GUL, status: 'Approved' }) });
  const app = await openApp('/admin/join-requests', server);
  await (await rowOf('gul@mail.test')).findByText('Technician: Main site');
  await chooseAction(app.user, 'Gül Kaya', action);
  const dialog = within(await screen.findByRole('alertdialog'));
  expect(dialog.getByText(question)).toBeInTheDocument();
  expect(server.sent(route)).toEqual([]);
  await app.user.click(dialog.getByRole('button', { name: action }));
  expect(await screen.findByText(result)).toBeInTheDocument();
  expect(server.sent(route)).toEqual([{ version: GUL.version }]);
  expect(server.asked(REQUEST_LIST)).toHaveLength(2);
});

test('a request that somebody else has decided is refused with the reason', async () => {
  const server = administration({ [`POST ${REQUEST_ROOT}/${GUL.id}/approve`]: () => problem(409, 'join.closed') });
  const app = await openApp('/admin/join-requests', server);
  await chooseAction(app.user, 'Gül Kaya', 'Approve');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Approve' }));
  await expectAlert('This was already decided or withdrawn.');
});

test('a new link is shown once with its QR code', async () => {
  const server = administration({ [ADD_LINK]: () => CREATED });
  const app = await openApp('/admin/join-requests', server);
  await app.user.click(await screen.findByRole('button', { name: 'Create a link' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Create a link' }));
  const site = dialog.getByRole('button', { name: /^Site/ });
  await app.user.click(site);
  await app.user.click(await listOf(site).findByRole('option', { name: 'Main site', hidden: true }));
  const role = dialog.getByRole('combobox', { name: /^Role/ });
  await app.user.click(role);
  expect(listOf(role).queryByRole('option', { name: 'Planner', hidden: true })).toBeNull();
  await app.user.click(await listOf(role).findByRole('option', { name: 'Technician', hidden: true }));
  const uses = dialog.getByRole('spinbutton', { name: /^Number of requests/ });
  await app.user.clear(uses);
  await app.user.type(uses, '40');
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  expect(await screen.findByRole('textbox', { name: 'Link' })).toHaveValue(CREATED.address);
  await app.user.click(screen.getByRole('button', { name: 'Copy the address' }));
  expect(await screen.findByText('Copied.')).toBeInTheDocument();
  await expect(navigator.clipboard.readText()).resolves.toBe(CREATED.address);
  expect(screen.getByRole('img', { name: 'QR code of the link' })).toHaveAttribute('src', expect.stringMatching(/^data:image\/svg\+xml/));
  expect(server.sent(ADD_LINK)).toEqual([{ facilityId: SITE.id, role: 'Technician', validDays: 7, maxUses: 40 }]);
  await app.user.click(screen.getByRole('button', { name: 'Close' }));
  expect(screen.queryByRole('textbox', { name: 'Link' })).toBeNull();
});

test('no link is made while its number of requests is no number', async () => {
  const server = administration({ [ADD_LINK]: () => CREATED });
  const app = await openApp('/admin/join-requests', server);
  await app.user.click(await screen.findByRole('button', { name: 'Create a link' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Create a link' }));
  const site = dialog.getByRole('button', { name: /^Site/ });
  await app.user.click(site);
  await app.user.click(await listOf(site).findByRole('option', { name: 'Main site', hidden: true }));
  const role = dialog.getByRole('combobox', { name: /^Role/ });
  await app.user.click(role);
  await app.user.click(await listOf(role).findByRole('option', { name: 'Technician', hidden: true }));
  const uses = dialog.getByRole('spinbutton', { name: /^Number of requests/ });
  await app.user.clear(uses);
  await app.user.type(uses, 'many');
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(uses).toHaveAccessibleDescription(/Check this value\./));
  expect(uses).toBeInvalid();
  expect(server.sent(ADD_LINK)).toEqual([]);

  await app.user.clear(uses);
  await app.user.type(uses, '40');
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(ADD_LINK)).toMatchObject([{ maxUses: 40 }]));
});

test('a site administrator makes links only for the own site', async () => {
  const app = await openApp('/admin/join-requests', administration({}, person([SITE.id])));
  await (await rowOf('gul@mail.test')).findByText('Technician: Main site');
  await app.user.click(screen.getByRole('button', { name: 'Create a link' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Create a link' }));
  const site = dialog.getByRole('button', { name: /^Site/ });
  await app.user.click(site);
  expect(await listOf(site).findByRole('option', { name: SITE.name, hidden: true })).toBeInTheDocument();
  expect(listOf(site).queryByRole('option', { name: OTHER_SITE.name, hidden: true })).toBeNull();
});

test('a link is withdrawn after a question, and a used up one has no action', async () => {
  const route = `POST ${LINK_ROOT}/${OPEN_LINK.id}/revoke`;
  const server = administration({ [route]: () => ({ ...OPEN_LINK, status: 'Revoked' }) });
  const app = await openApp('/admin/join-requests', server);
  const open = await rowOf('Technician: Main site');
  expect(open.getByText(`${OPEN_LINK.uses} of ${OPEN_LINK.maxUses}`)).toBeInTheDocument();
  expect((await rowOf(`Requester: ${OTHER_SITE.name}`)).queryByRole('button')).toBeNull();
  await app.user.click(open.getByRole('button', { name: 'Actions for the link to Main site, Technician' }));
  await app.user.click(await screen.findByRole('menuitem', { name: 'Withdraw', hidden: true }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(server.sent(route)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Withdraw' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: OPEN_LINK.version }]));
  await waitFor(() => expect(server.asked(LINK_LIST)).toHaveLength(2));
  expect(await screen.findByText('The link is not valid any more.')).toBeInTheDocument();
});

test('only the administration sees that the links send no emails', async () => {
  const limit = `GET ${LINK_ROOT}/mail-limit`;
  await openApp('/admin/join-requests', administration({ [limit]: () => ({ isReached: true }) }));
  expect(await screen.findByText(/^The links send no emails at the moment/)).toBeInTheDocument();
});

test('a new person may add a phone number, which its code confirms', async () => {
  const server = new FakeApi({ ...VISITOR, ...preview(false, true), [PHONE_CODE]: () => undefined, [ASK]: () => undefined });
  const app = await openApp(PROVEN, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Your name/ }), 'Gül Kaya');
  await app.user.type(screen.getByLabelText(/^Password/), 'a new long password');
  expect(screen.queryByRole('textbox', { name: /^Code from the text message/ })).toBeNull();
  await app.user.type(screen.getByRole('textbox', { name: /^Phone number/ }), ' +44 20 7946 0002 ');
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  expect(await screen.findByText(SENT)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Send another code' })).toBeInTheDocument();
  expect(server.sent(PHONE_CODE)).toEqual([{ code: PROOF_CODE, phone: '+44 20 7946 0002', language: 'en' }]);
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  expect(screen.getByRole('textbox', { name: /^Code from the text message/ })).toBeInvalid();
  expect(server.sent(ASK)).toEqual([]);
  await app.user.type(screen.getByRole('textbox', { name: /^Code from the text message/ }), DIGITS);
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  expect(await screen.findByText(ASKED)).toBeInTheDocument();
  expect(server.sent(ASK)).toEqual([{
    code: PROOF_CODE, displayName: 'Gül Kaya', password: 'a new long password', phone: '+44 20 7946 0002', phoneCode: DIGITS,
  }]);
});

test('the phone number can stay empty', async () => {
  const server = new FakeApi({ ...VISITOR, ...preview(true, true), [ASK]: () => undefined });
  const app = await openApp(PROVEN, server);
  await screen.findByRole('textbox', { name: /^Phone number/ });
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  expect(await screen.findByText(ASKED)).toBeInTheDocument();
  expect(server.sent(ASK)).toEqual([{ code: PROOF_CODE, displayName: null, password: null }]);
});

test('an old code is refused, and another number needs another code', async () => {
  const server = new FakeApi({
    ...VISITOR, ...preview(true, true), [PHONE_CODE]: () => problem(409, 'phone.too_soon'), [ASK]: () => problem(400, 'phone.code_invalid'),
  });
  const app = await openApp(PROVEN, server);
  const phone = await screen.findByRole('textbox', { name: /^Phone number/ });
  await app.user.type(phone, '+442079460002');
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  await expectAlert('A message was sent a moment ago. Wait one minute before you ask for another.');
  await app.user.type(screen.getByRole('textbox', { name: /^Code from the text message/ }), DIGITS);
  await app.user.click(screen.getByRole('button', { name: 'Ask to join' }));
  await expectAlert('This code is not valid any more. Enter the newest one, or ask for another.');
  await app.user.type(phone, '9');
  expect(screen.getByRole('textbox', { name: /^Code from the text message/ })).toHaveValue('');
  expect(screen.queryByText('This code is not valid any more. Enter the newest one, or ask for another.')).toBeNull();
  expect(screen.queryByText(/^A message was sent a moment ago/)).toBeNull();
});

test('each code that is sent to a guest is announced, until the number changes', async () => {
  let sent = 0;
  const reply = () => {
    sent += 1;
    return sent === 2 ? problem(409, 'phone.too_soon') : undefined;
  };
  const app = await openApp(PROVEN, new FakeApi({ ...VISITOR, ...preview(true, true), [PHONE_CODE]: reply }));
  const phone = await screen.findByRole('textbox', { name: /^Phone number/ });
  await app.user.type(phone, '+44 20 7946 0002');
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  expect(await screen.findByText(SENT)).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Send another code' }));
  await expectAlert('A message was sent a moment ago. Wait one minute before you ask for another.');
  expect(screen.queryByText(SENT)).toBeNull();
  await app.user.click(screen.getByRole('button', { name: 'Send me a code' }));
  expect(await screen.findByText(SENT)).toBeInTheDocument();
  await app.user.type(phone, '9');
  expect(screen.queryByText(/^A code is on its way/)).toBeNull();
  expect(screen.getByRole('button', { name: 'Send me a code' })).toBeInTheDocument();
});

// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BY_PHONE, CODE, DENIZ, FILIZ, INVITATIONS, PHONE } from '../../../test/invitations';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, memberOfTwo, NORTH, SOUTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const ROOT = `/orgs/${NORTH.id}/invitations`;
const LIST = `GET ${ROOT}`;
const ADD = `POST ${ROOT}`;
const ACCEPT = 'POST /invitations/accept';
const SWITCH = 'POST /auth/organization';
const LINK = `/invitations/accept#code=${CODE}`;
const OPTIONS = `GET ${ROOT}/options`;
const ADDRESS = 'POST /invitations/address';
const PHONE_LINK = `/invitations/phone#code=${CODE}`;
const VISITOR = { 'GET /me': problem(401, 'auth.required') };

type App = Awaited<ReturnType<typeof openApp>>;

/** Gives the browser a list of contacts, as Chrome on Android has one. */
function giveContacts(select: () => Promise<{ tel?: string[] }[]>) {
  const spy = vi.fn(select);
  Object.defineProperty(navigator, 'contacts', { configurable: true, value: { select: spy } });
  return spy;
}

afterEach(() => {
  Reflect.deleteProperty(navigator, 'contacts');
});

const refusePicker = () => Promise.reject(new DOMException('Refused', 'NotAllowedError'));

const byPhone = (more: Record<string, Handler | Reply> = {}) => invitations({ [OPTIONS]: () => ({ byPhone: true }), ...more });

async function openDialog(app: App) {
  await app.user.click(await screen.findByRole('button', { name: 'Invite a person' }));
  return within(await screen.findByRole('dialog', { name: 'Invite a person' }));
}

async function openPhoneDialog(app: App) {
  const dialog = await openDialog(app);
  await app.user.click(await dialog.findByRole('radio', { name: 'Text message' }));
  return dialog;
}

async function savePlanner(app: App, dialog: Awaited<ReturnType<typeof openDialog>>) {
  const planner = dialog.getByRole('combobox', { name: /^Planner/ });
  await app.user.click(planner);
  await app.user.click(await listOf(planner).findByRole('option', { name: 'Main site', hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
}

const GRANTS = [{ role: 'Planner', facilityId: SITE.id }];

function person(facilityIds: string[] | null) {
  const permissions: Permission[] = ['AssignRoles', 'ViewLocations'];
  return account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) });
}

function invitations(more: Record<string, Handler | Reply> = {}, who = person(null)) {
  return new FakeApi({
    'GET /me': who,
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [LIST]: () => ({ items: INVITATIONS, total: INVITATIONS.length }),
    ...more,
  });
}

test('the list shows whom somebody invited, with which roles and until when', async () => {
  await openApp('/admin/invitations', invitations());
  const deniz = await rowOf('deniz@north.test');
  expect(await deniz.findByText('Planner: Main site')).toBeInTheDocument();
  expect(deniz.getByText('Open')).toBeInTheDocument();
  expect(deniz.getByText('Dec 27, 2026, 12:00 PM')).toBeInTheDocument();
  expect(deniz.getByText('Ada Yılmaz')).toBeInTheDocument();
  // An accepted invitation is history.
  expect((await rowOf('efe@north.test')).queryByRole('button')).toBeNull();
});

test('the filters stand in the address and go to the server', async () => {
  const server = invitations();
  await openApp('/admin/invitations?status=Expired&search=north', server);
  await rowOf('deniz@north.test');
  expect(server.asked(LIST)).toEqual(['search=north&status=Expired&page=1&pageSize=25']);
});

test('an unknown status in the address is left out', async () => {
  const server = invitations();
  await openApp('/admin/invitations?status=Nonsense', server);
  await rowOf('deniz@north.test');
  expect(server.asked(LIST)).toEqual(['page=1&pageSize=25']);
});

test('a person is invited with roles per site', async () => {
  const server = invitations({ [ADD]: () => DENIZ });
  const app = await openApp('/admin/invitations', server);
  await app.user.click(await screen.findByRole('button', { name: 'Invite a person' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Invite a person' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Email address/ }), ' deniz@north.test ');
  const planner = dialog.getByRole('combobox', { name: /^Planner/ });
  await app.user.click(planner);
  await app.user.click(await listOf(planner).findByRole('option', { name: 'Main site', hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(ADD)).toEqual([
    { email: 'deniz@north.test', grants: [{ role: 'Planner', facilityId: SITE.id }] },
  ]));
  expect(await screen.findByText('An email with the link is on its way to deniz@north.test.')).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('an invitation without a role is not sent', async () => {
  const server = invitations();
  const app = await openApp('/admin/invitations', server);
  await app.user.click(await screen.findByRole('button', { name: 'Invite a person' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Invite a person' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Email address/ }), 'deniz@north.test');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Choose at least one role.')).toBeInTheDocument();
  expect(server.sent(ADD)).toEqual([]);
});

test('a site administrator invites only for the own site and names no organization administrator', async () => {
  const app = await openApp('/admin/invitations', invitations({}, person([SITE.id])));
  await app.user.click(await screen.findByRole('button', { name: 'Invite a person' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Invite a person' }));
  expect(dialog.queryByRole('checkbox')).toBeNull();
  const planner = dialog.getByRole('combobox', { name: /^Planner/ });
  await app.user.click(planner);
  expect(await listOf(planner).findByRole('option', { name: 'Main site', hidden: true })).toBeInTheDocument();
  expect(listOf(planner).queryByRole('option', { name: 'West site', hidden: true })).toBeNull();
});

test('an expired invitation is sent again', async () => {
  const route = `POST ${ROOT}/${FILIZ.id}/resend`;
  const server = invitations({ [route]: () => ({ ...FILIZ, status: 'Pending' }) });
  const app = await openApp('/admin/invitations', server);
  await chooseAction(app.user, 'filiz@north.test', 'Send again');
  expect(await screen.findByText('An email with the link is on its way to filiz@north.test.')).toBeInTheDocument();
  expect(server.sent(route)).toEqual([{ version: FILIZ.version }]);
});

test('an invitation is withdrawn after a question, and a refusal is told', async () => {
  const route = `POST ${ROOT}/${DENIZ.id}/revoke`;
  const server = invitations({ [route]: () => problem(409, 'invitation.closed') });
  const app = await openApp('/admin/invitations', server);
  await chooseAction(app.user, 'deniz@north.test', 'Withdraw');
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText('The link in the email to deniz@north.test stops working at once.')).toBeInTheDocument();
  expect(server.sent(route)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Withdraw' }));
  await expectAlert('This invitation has already been accepted or withdrawn.');
  expect(server.sent(route)).toEqual([{ version: DENIZ.version }]);
});

test('a new person accepts with a name and a password and is signed in', async () => {
  const server = new FakeApi({ ...VISITOR, [ACCEPT]: () => ({ organizationId: NORTH.id }) });
  const app = await openApp(LINK, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Your name/ }), ' Deniz Ak ');
  await app.user.type(screen.getByLabelText(/^Password/), 'a new long password');
  server.on({ 'GET /me': account() });
  await app.user.click(screen.getByRole('button', { name: 'Create the account' }));
  await waitFor(() => expect(app.address()).toBe('/'));
  expect(server.sent(ACCEPT)).toEqual([{ code: CODE, displayName: 'Deniz Ak', password: 'a new long password' }]);
  expect(server.sent(SWITCH)).toEqual([]);
});

test('who has an account signs in first, and the code never goes into the part of an address that a server sees', async () => {
  const server = new FakeApi({
    ...VISITOR,
    'POST /auth/providers/discover': { providers: [{ id: 'p1', name: 'Entra', kind: 'Oidc' }] },
    'POST /auth/local/sign-in': () => undefined,
  });
  const app = await openApp(LINK, server);
  await app.user.click(await screen.findByRole('link', { name: 'I already have an account' }));
  await app.user.type(await screen.findByRole('textbox', { name: /Organization/ }), 'south');
  expect(app.router.state.location).toMatchObject({
    pathname: '/sign-in', search: '?next=%2Finvitations%2Faccept', hash: `#code=${CODE}`,
  });
  await app.user.type(screen.getByRole('textbox', { name: /Email address/ }), 'ada@north.test');
  await app.user.click(screen.getByRole('button', { name: 'Continue' }));
  const external = await screen.findByRole('link', { name: 'Continue with Entra' });
  expect(external.getAttribute('href')).toBe('/api/v1/auth/oidc/p1/challenge?returnUrl=%2Finvitations%2Faccept');
  await app.user.type(screen.getByLabelText(/^Password/), 'the old password');
  server.on({ 'GET /me': memberOfTwo() });
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));
  expect(await screen.findByRole('button', { name: 'Join the organization' })).toBeInTheDocument();
  expect(app.router.state.location.hash).toBe(`#code=${CODE}`);
});

test('a signed-in person joins with the own account and opens the new organization', async () => {
  const server = new FakeApi({
    'GET /me': account(), [ACCEPT]: () => ({ organizationId: SOUTH.id }), [SWITCH]: () => undefined,
  });
  const app = await openApp(LINK, server);
  expect(await screen.findByText(/^You are signed in as ada@north.test/)).toBeInTheDocument();
  expect(screen.queryByLabelText(/^Password/)).toBeNull();
  await app.user.click(screen.getByRole('button', { name: 'Join the organization' }));
  await waitFor(() => expect(app.address()).toBe('/'));
  expect(server.sent(ACCEPT)).toEqual([{ code: CODE, displayName: null, password: null }]);
  expect(server.sent(SWITCH)).toEqual([{ organizationId: SOUTH.id }]);
});

test('an invitation for another person is refused with the way out', async () => {
  const server = new FakeApi({
    'GET /me': account(), [ACCEPT]: () => problem(409, 'invitation.other_account'), 'POST /auth/sign-out': () => ({ logoutUrl: null }),
  });
  const app = await openApp(LINK, server);
  await app.user.click(await screen.findByRole('button', { name: 'Join the organization' }));
  await expectAlert('This invitation is for another person.');
  await app.user.click(screen.getByRole('button', { name: 'Sign out' }));
  await waitFor(() => expect(app.address()).toBe('/sign-in'));
});

test('a link that is not valid any more is explained', async () => {
  const server = new FakeApi({ ...VISITOR, [ACCEPT]: () => problem(400, 'invitation.invalid') });
  const app = await openApp(LINK, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Your name/ }), 'Deniz');
  await app.user.type(screen.getByLabelText(/^Password/), 'a new long password');
  await app.user.click(screen.getByRole('button', { name: 'Create the account' }));
  await expectAlert('This invitation is not valid any more. Ask for a new one.');
});

test('a link without its code leads to the page where the whole link is pasted', async () => {
  const app = await openApp('/invitations/accept', new FakeApi(VISITOR));
  expect(await screen.findByText('This link is not complete. Open the link in the email again.')).toBeInTheDocument();
  await app.user.click(screen.getByRole('link', { name: 'Paste the link' }));
  const field = await screen.findByRole('textbox', { name: /^Link from the email/ });
  await app.user.type(field, 'https://elsewhere.test/');
  await app.user.click(screen.getByRole('button', { name: 'Open the invitation' }));
  await waitFor(() => expect(field).toHaveAccessibleDescription(/This is not a link of an invitation\./));
  expect(field).toHaveFocus();
  expect(app.address()).toBe('/invitations');
  await app.user.clear(field);
  await app.user.type(field, `https://facility.test${LINK}`);
  await app.user.click(screen.getByRole('button', { name: 'Open the invitation' }));
  expect(await screen.findByRole('button', { name: 'Create the account' })).toBeInTheDocument();
  expect(app.router.state.location.hash).toBe(`#code=${CODE}`);
});

test('only who may give roles finds the invitations', async () => {
  await openApp('/', invitations());
  expect(await screen.findByRole('link', { name: 'Invitations' })).toHaveAttribute('href', '/admin/invitations');
});

test('without text messages the form is the one for an email', async () => {
  const server = invitations();
  const dialog = await openDialog(await openApp('/admin/invitations', server));
  await waitFor(() => expect(server.asked(OPTIONS)).toHaveLength(1));
  expect(dialog.queryByRole('radio')).toBeNull();
  expect(dialog.getByRole('textbox', { name: /^Email address/ })).toBeInTheDocument();
});

test('a browser without a list of contacts takes a typed number', async () => {
  const server = byPhone({ [ADD]: () => BY_PHONE });
  const app = await openApp('/admin/invitations', server);
  const dialog = await openPhoneDialog(app);
  expect(dialog.queryByRole('textbox', { name: /^Email address/ })).toBeNull();
  expect(dialog.queryByRole('button', { name: 'Choose from my contacts' })).toBeNull();
  await app.user.type(dialog.getByRole('textbox', { name: /^Phone number/ }), ' +44 20 7946 0001 ');
  await savePlanner(app, dialog);
  expect(await screen.findByText(`A text message with the link is on its way to ${PHONE}.`)).toBeInTheDocument();
  expect(server.sent(ADD)).toEqual([{ email: '', phone: '+44 20 7946 0001', grants: GRANTS }]);
});

test('a number without its country is explained at its field', async () => {
  const server = byPhone({ [ADD]: () => problem(400, 'validation.failed', { errors: { phone: ['phone_number'] } }) });
  const app = await openApp('/admin/invitations', server);
  const dialog = await openPhoneDialog(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Phone number/ }), '020 7946 0001');
  await savePlanner(app, dialog);
  expect(await dialog.findByText('Start with the country, such as +44 20 7946 0000.')).toBeInTheDocument();
});

test('only the number of the chosen contact is asked for, and nothing is sent before saving', async () => {
  const select = giveContacts(() => Promise.resolve([{ tel: [PHONE] }]));
  const server = byPhone({ [ADD]: () => BY_PHONE });
  const app = await openApp('/admin/invitations', server);
  const dialog = await openPhoneDialog(app);
  await app.user.click(dialog.getByRole('button', { name: 'Choose from my contacts' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Phone number/ })).toHaveValue(PHONE));
  expect(select.mock.calls).toEqual([[['tel'], { multiple: false }]]);
  expect(server.sent(ADD)).toEqual([]);
  await savePlanner(app, dialog);
  await waitFor(() => expect(server.sent(ADD)).toEqual([{ email: '', phone: PHONE, grants: GRANTS }]));
});

test('of a contact with several numbers one is chosen', async () => {
  giveContacts(() => Promise.resolve([{ tel: ['+442079460003', PHONE, PHONE] }]));
  const app = await openApp('/admin/invitations', byPhone());
  const dialog = await openPhoneDialog(app);
  await app.user.click(dialog.getByRole('button', { name: 'Choose from my contacts' }));
  const numbers = await dialog.findByRole('combobox', { name: /^Number of this contact/ });
  expect(dialog.getByRole('textbox', { name: /^Phone number/ })).toHaveValue('');
  await app.user.click(numbers);
  await app.user.click(await listOf(numbers).findByRole('option', { name: PHONE, hidden: true }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Phone number/, hidden: true })).toHaveValue(PHONE));
});

test.each([
  ['refuses the contacts', refusePicker, 'Your contacts cannot be opened. Type the number.'],
  ['chooses a contact without a number', () => Promise.resolve([{ tel: [] }]),
    'This contact has no phone number. Choose another one, or type the number.'],
])('who %s types the number', async (_what, select, told) => {
  giveContacts(select);
  const server = byPhone({ [ADD]: () => BY_PHONE });
  const app = await openApp('/admin/invitations', server);
  const dialog = await openPhoneDialog(app);
  await app.user.click(dialog.getByRole('button', { name: 'Choose from my contacts' }));
  await expectAlert(told);
  await app.user.type(dialog.getByRole('textbox', { name: /^Phone number/ }), PHONE);
  await savePlanner(app, dialog);
  await waitFor(() => expect(server.sent(ADD)).toEqual([{ email: '', phone: PHONE, grants: GRANTS }]));
});

test('after the contacts were refused an invitation by email goes out as always', async () => {
  giveContacts(refusePicker);
  const server = byPhone({ [ADD]: () => DENIZ });
  const app = await openApp('/admin/invitations', server);
  const dialog = await openPhoneDialog(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Phone number/ }), '12');
  await app.user.click(dialog.getByRole('button', { name: 'Choose from my contacts' }));
  await expectAlert('Your contacts cannot be opened. Type the number.');
  await app.user.click(dialog.getByRole('radio', { name: 'Email' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Email address/ }), 'deniz@north.test');
  await savePlanner(app, dialog);
  await waitFor(() => expect(server.sent(ADD)).toEqual([{ email: 'deniz@north.test', grants: GRANTS }]));
});

test('closing the contacts without a choice changes nothing', async () => {
  const select = giveContacts(() => Promise.resolve([]));
  const app = await openApp('/admin/invitations', byPhone());
  const dialog = await openPhoneDialog(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Phone number/ }), PHONE);
  await app.user.click(dialog.getByRole('button', { name: 'Choose from my contacts' }));
  await waitFor(() => expect(select).toHaveBeenCalledOnce());
  expect(dialog.getByRole('textbox', { name: /^Phone number/ })).toHaveValue(PHONE);
  expect(dialog.queryByText(/^This contact has no phone number/)).toBeNull();
});

test('an invitation by phone is listed, sent again and withdrawn by its number', async () => {
  const resend = `POST ${ROOT}/${BY_PHONE.id}/resend`;
  const app = await openApp('/admin/invitations', invitations({ [resend]: () => BY_PHONE }));
  await chooseAction(app.user, PHONE, 'Send again');
  expect(await screen.findByText(`A text message with the link is on its way to ${PHONE}.`)).toBeInTheDocument();
  await chooseAction(app.user, PHONE, 'Withdraw');
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText(`All links that were sent for ${PHONE} stop working at once.`)).toBeInTheDocument();
});

test('who was invited by phone names an address, and the answer does not tell whether it can be used', async () => {
  const server = new FakeApi({ ...VISITOR, [ADDRESS]: () => undefined });
  const app = await openApp(PHONE_LINK, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Email address/ }), ' deniz@north.test ');
  await app.user.click(screen.getByRole('button', { name: 'Send me the link' }));
  expect(await screen.findByText(/^If this address can be used, an email with a link is on its way to it\./)).toBeInTheDocument();
  expect(server.sent(ADDRESS)).toEqual([{ code: CODE, email: 'deniz@north.test' }]);
  // Browsers never send the part after the # to a server.
  expect(app.router.state.location).toMatchObject({ pathname: '/invitations/phone', search: '', hash: `#code=${CODE}` });
});

test('a link of a text message that is withdrawn or not complete is explained', async () => {
  const server = new FakeApi({ ...VISITOR, [ADDRESS]: () => problem(400, 'invitation.invalid') });
  const app = await openApp(PHONE_LINK, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Email address/ }), 'deniz@north.test');
  await app.user.click(screen.getByRole('button', { name: 'Send me the link' }));
  await expectAlert('This invitation is not valid any more. Ask for a new one.');
  app.unmount();
  await openApp('/invitations/phone', server);
  expect(await screen.findByText('This link is not complete. Open the link in the text message again.')).toBeInTheDocument();
  expect(screen.queryByRole('textbox')).toBeNull();
});

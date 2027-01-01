// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { SETTINGS } from '../../../test/files';
import { openApp } from '../../../test/openApp';
import { account, memberOfTwo, NORTH, WHOLE_ORGANIZATION } from '../../../test/people';
import { CLEARED, DATA_REQUESTS, GONE, MINE, OWN_REQUESTS, STAYING, WRONG_NAME } from '../../../test/personalData';
import { chooseAction, rowOf } from '../../../test/queries';
import { keptWork } from '../../keptWork';
import { leaveTo } from '../../leave';

vi.mock('../../leave', () => ({ leaveTo: vi.fn() }));

const OWN = '/profile/data';
const ADMIN = '/admin/personal-data';
const LIST = `/orgs/${NORTH.id}/personal-data-requests`;
const PROVIDER = '0199b3a0-0000-7000-8000-0000000000b2';
const NOTHING = { password: null, code: null, recoveryCode: null };

const ownServer = (more: Record<string, Handler | object> = {}) => new FakeApi({
  'GET /me': memberOfTwo(),
  'GET /profile/security': { hasPassword: true, mfaEnabled: false, recoveryCodesLeft: 0 },
  'GET /profile/data-requests': { items: OWN_REQUESTS, total: OWN_REQUESTS.length },
  [`GET /orgs/${NORTH.id}/settings`]: { ...SETTINGS, personalDataNote: 'We keep records of work for five years.' },
  ...more,
});
const adminServer = (more: Record<string, Handler | object> = {}) => new FakeApi({
  'GET /me': account({ permissions: WHOLE_ORGANIZATION }),
  [`GET ${LIST}`]: { items: DATA_REQUESTS, total: DATA_REQUESTS.length },
  ...more,
});
const signedInWith = (kind: 'Oidc' | 'Ldap') => memberOfTwo({ provider: { kind, id: PROVIDER, name: 'Campus ID' } });

/** Unsaved work of an open editor. A deliberate exit must not leave it in the tab. */
const keepSomething = () => {
  keptWork.keep({ organizationId: NORTH.id, personId: 'somebody', what: 'procedure:one' }, { version: 1 });
  expect(keptParts()).toHaveLength(1);
};
const keptParts = () => Object.keys(window.sessionStorage).filter((key) => key.startsWith('proteofm.work:'));

test('the state, the result and what stays are visible', async () => {
  await openApp(OWN, ownServer());

  const open = await rowOf('My phone number is wrong.');
  expect(open.getByText('Open')).toBeInTheDocument();
  const decided = await rowOf('Delete my personal data');
  expect(decided.getByText('We clear it when you leave.')).toBeInTheDocument();
  expect(decided.getByText('Approved')).toBeInTheDocument();
  expect(decided.getByText('Personal details in this organization: pending. The person is still a member.')).toBeInTheDocument();
  expect(decided.getByText('Work history: kept. Records of work stay as evidence and show a neutral name.')).toBeInTheDocument();
  expect(screen.getByText('We keep records of work for five years.')).toBeInTheDocument();
});

test('a request is confirmed with the password and starts nothing else', async () => {
  const server = ownServer({ 'POST /profile/data-requests': () => OWN_REQUESTS[1] });
  const { user } = await openApp(OWN, server);

  await user.click(await screen.findByRole('radio', { name: /^Delete my personal data/ }));
  await user.click(screen.getByRole('button', { name: 'Send request' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old words');
  await user.click(screen.getByRole('button', { name: 'Send request' }));

  expect(await screen.findByText('Your request is sent. Nothing has changed yet.')).toBeInTheDocument();
  expect(server.sent('POST /profile/data-requests')).toEqual([
    { kind: 'Deletion', details: null, confirmation: { ...NOTHING, password: 'old words' } },
  ]);
  expect(server.calls.filter(({ route }) => route.startsWith('POST')).map(({ route }) => route)).toEqual(['POST /profile/data-requests']);
});

test('a correction needs words, and a second try after a lost answer is the same request', async () => {
  let isLost = true;
  const server = ownServer({
    'POST /profile/data-requests': () => {
      if (isLost) {
        isLost = false;
        throw new TypeError('The connection is lost');
      }

      return problem(409, 'idempotency.replayed');
    },
  });
  const { user } = await openApp(OWN, server);
  await user.click(await screen.findByRole('button', { name: 'Send request' }));
  const details = screen.getByLabelText(/^Details/);
  await waitFor(() => expect(details).toHaveFocus());

  await user.type(details, 'My name is Mira Su.');
  await user.click(screen.getByRole('button', { name: 'Send request' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old words');
  await user.click(screen.getByRole('button', { name: 'Send request' }));
  await waitFor(() => expect(server.sent('POST /profile/data-requests')).toHaveLength(1));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Send request' })).not.toHaveAttribute('aria-disabled', 'true'));
  await user.click(screen.getByRole('button', { name: 'Send request' }));

  expect(await screen.findByText('Your request is sent. Nothing has changed yet.')).toBeInTheDocument();
  const keys = server.calls.filter(({ route }) => route === 'POST /profile/data-requests').map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toHaveLength(2);
  expect(new Set(keys).size).toBe(1);
});

test('leaving names what stays, asks for the password and ends the session', async () => {
  const server = ownServer({ 'POST /profile/leave': () => undefined });
  const { user, address } = await openApp(OWN, server);
  expect(await screen.findByText(/^Your account and your memberships in other organizations stay\./)).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Leave North Campus' }));
  await waitFor(() => expect(screen.getByText(/You lose the access to North Campus at once\./)).toHaveFocus());
  expect(server.sent('POST /profile/leave')).toEqual([]);
  keepSomething();
  await user.type(await screen.findByLabelText(/^Password/), 'old words');
  await user.click(screen.getByRole('button', { name: 'Leave North Campus' }));

  await waitFor(() => expect(address()).toBe('/sign-in'));
  expect(server.sent('POST /profile/leave')).toEqual([{ ...NOTHING, password: 'old words' }]);
  expect(keptParts()).toEqual([]);
});

test('the last administrator is told why leaving is refused', async () => {
  const { user, address } = await openApp(OWN, ownServer({ 'POST /profile/leave': problem(409, 'member.last_admin') }));

  await user.click(await screen.findByRole('button', { name: 'Leave North Campus' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old words');
  await user.click(screen.getByRole('button', { name: 'Leave North Campus' }));

  await expectAlert('The organization needs at least one administrator.');
  expect(address()).toBe(OWN);
});

test('a person of a provider confirms there, and a refusal is shown after the return', async () => {
  const server = ownServer({
    'GET /me': signedInWith('Oidc'),
    'POST /profile/reauthenticate': { redirectUrl: 'https://id.test/authorize' },
    'POST /profile/leave': problem(403, 'auth.reauthentication_required'),
  });
  const { user } = await openApp(`${OWN}?error=auth.federation_failed`, server);
  await expectAlert('The sign-in was not accepted. Your administrator may have to approve it first.');

  await user.click(screen.getByRole('button', { name: 'Leave North Campus' }));
  await user.click(await screen.findByRole('button', { name: 'Leave North Campus' }));
  await expectAlert('Sign in again with the way that this organization asks for.');
  expect(server.sent('POST /profile/leave')).toEqual([NOTHING]);

  await user.click(screen.getByRole('button', { name: 'Confirm again' }));
  await waitFor(() => expect(leaveTo).toHaveBeenCalledWith('https://id.test/authorize'));
});

test('closing asks for the password of the account even after a sign-in at a directory', async () => {
  const server = ownServer({ 'GET /me': signedInWith('Ldap'), 'POST /profile/close': () => undefined });
  keepSomething();
  const { user, address } = await openApp(OWN, server);
  expect(await screen.findByText(/Sign out and sign in again\./)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Confirm again' })).toBeNull();

  await user.click(screen.getByRole('button', { name: 'Close account' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old words');
  await user.click(screen.getByRole('button', { name: 'Close account' }));

  await waitFor(() => expect(address()).toBe('/sign-in'));
  expect(server.sent('POST /profile/close')).toEqual([{ ...NOTHING, password: 'old words' }]);
  expect(keptParts()).toEqual([]);
});

test('an approval needs a reason and says what it clears', async () => {
  const server = adminServer({ [`POST ${LIST}/${GONE.id}/approve`]: () => CLEARED });
  const { user } = await openApp(ADMIN, server);

  await chooseAction(user, GONE.displayName, 'Approve');
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByText(/This cannot be undone\. Work history and audit trail stay/)).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Approve' }));
  expect(server.sent(`POST ${LIST}/${GONE.id}/approve`)).toEqual([]);
  await user.type(dialog.getByLabelText(/^Reason/), 'Nothing speaks against it.');
  await user.click(dialog.getByRole('button', { name: 'Approve' }));

  expect(await screen.findByText('The request of Deniz Ak is approved.')).toBeInTheDocument();
  expect(server.sent(`POST ${LIST}/${GONE.id}/approve`)).toEqual([{ reason: 'Nothing speaks against it.', version: 1 }]);
});

test('each kind of request says what an approval does', async () => {
  const { user } = await openApp(ADMIN, adminServer());

  await chooseAction(user, STAYING.displayName, 'Approve');
  expect(await screen.findByText(/The personal fields are cleared when the membership ends\./)).toBeInTheDocument();
  await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancel' }));
  await chooseAction(user, WRONG_NAME.displayName, 'Approve');
  expect(await screen.findByText(/^The approval changes no data by itself\./)).toBeInTheDocument();
});

test('a request that somebody else has decided can be read again', async () => {
  const server = adminServer({ [`POST ${LIST}/${GONE.id}/reject`]: problem(409, 'version.conflict') });
  const { user } = await openApp(ADMIN, server);

  await chooseAction(user, GONE.displayName, 'Reject');
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByLabelText(/^Reason/), 'We need it.');
  await user.click(dialog.getByRole('button', { name: 'Reject' }));
  const before = server.asked(`GET ${LIST}`).length;
  await user.click(await dialog.findByRole('button', { name: 'Load the current version' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Load the current version?' })).getByRole('button', { name: 'Close and load' }));

  await waitFor(() => expect(server.asked(`GET ${LIST}`).length).toBeGreaterThan(before));
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('the own request and a decided one offer no decision', async () => {
  await openApp(ADMIN, adminServer());

  const own = await rowOf(MINE.displayName);
  expect(own.getByText('Another administrator has to decide this request.')).toBeInTheDocument();
  expect(own.queryByRole('button')).toBeNull();
  const decided = await rowOf(CLEARED.displayName);
  expect(decided.getByText('Personal details in this organization: cleared')).toBeInTheDocument();
  expect(decided.queryByRole('button')).toBeNull();
});

test('only who may decide sees the page in the navigation', async () => {
  const { unmount } = await openApp('/menu', adminServer());
  expect((await screen.findAllByRole('link', { name: 'Personal data requests' })).length).toBeGreaterThan(0);
  unmount();

  await openApp('/menu', new FakeApi({ 'GET /me': account() }));
  expect((await screen.findAllByRole('link', { name: 'Personal data' })).length).toBeGreaterThan(0);
  expect(screen.queryByRole('link', { name: 'Personal data requests' })).toBeNull();
});

// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { LDAP, OIDC, type ProviderView } from '../../../test/connections';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, administrator, NORTH } from '../../../test/people';
import { screenOf } from '../../../test/screens';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `${ORG}/auth-providers`;
/** The administration of one organization with the given connections. */
function administration(providers: ProviderView[], more: Record<string, Handler | Reply> = {}) {
  const empty = Object.fromEntries(providers.flatMap(({ id }) => [
    [`GET ${LIST}/${id}/events`, () => []], [`GET ${LIST}/${id}/identities`, () => []],
  ]));
  return new FakeApi({
    'GET /me': administrator(), [`GET ${LIST}`]: () => providers, [`GET ${ORG}/link-requests`]: () => [], ...empty, ...more,
  });
}

const at = (provider: ProviderView) => `/admin/authentication?connection=${provider.id}`;

test('the list shows the state of every connection', async () => {
  await openApp('/admin/authentication', administration([OIDC, LDAP]));
  const directory = (await screen.findByText('North directory')).closest('tr') as HTMLElement;
  expect(within(directory).getByText('On')).toBeInTheDocument();
  expect(within(directory).getByText('Dec 24, 2026, 12:30 PM')).toBeInTheDocument();
  const entra = screen.getByText('North Entra').closest('tr') as HTMLElement;
  expect(within(entra).getByText('Off')).toBeInTheDocument();
  expect(within(entra).getByText('Never')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open North Entra' })).toHaveAttribute('href', at(OIDC));
  expect(screen.getByRole('heading', { name: 'Emergency access' })).toBeInTheDocument();
});

test('on a phone the facts of a connection stand below its name', async () => {
  screenOf(390);
  await openApp('/admin/authentication', administration([OIDC, LDAP]));
  const directory = (await screen.findByText('North directory')).closest('td') as HTMLElement;
  expect(within(directory).getByText('On')).toBeVisible();
  expect(within(directory).getByText('Dec 24, 2026, 12:30 PM')).toBeVisible();
  expect(within(directory).getByRole('link', { name: 'Open North directory' })).toHaveAttribute('href', at(LDAP));
});

test('a member without the permission is refused', async () => {
  const server = new FakeApi({
    'GET /me': account(), [`GET ${LIST}`]: problem(403, 'auth.forbidden'), [`GET ${ORG}/link-requests`]: problem(403, 'auth.forbidden'),
  });
  await openApp('/admin/authentication', server);
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('link', { name: 'Add a connection' })).toBeNull();
});

test('a directory connection is created and opened', async () => {
  const providers: ProviderView[] = [];
  const server = administration(providers, {
    [`POST ${LIST}`]: () => { providers.push(LDAP); return LDAP; },
    [`GET ${LIST}/${LDAP.id}/events`]: () => [], [`GET ${LIST}/${LDAP.id}/identities`]: () => [],
  });
  const app = await openApp('/admin/authentication?connection=new', server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Name/ }), 'North directory');
  await app.user.click(screen.getByRole('radio', { name: 'Directory (LDAP)' }));
  expect(screen.getByRole('textbox', { name: /^Name/ })).toHaveValue('North directory');
  await app.user.type(screen.getByRole('textbox', { name: /^Servers/ }), 'ldap1.north.test:636\n ldap2.north.test:636 \n');
  await app.user.type(screen.getByRole('textbox', { name: /^Account for searches/ }), 'cn=reader');
  await app.user.type(screen.getByLabelText(/^Password of that account/), 'secret');
  await app.user.type(screen.getByRole('textbox', { name: /^Search below/ }), 'ou=people');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));

  expect(await screen.findByRole('heading', { level: 1, name: 'North directory' })).toBeInTheDocument();
  expect(app.address()).toBe(at(LDAP));
  expect(server.sent(`POST ${LIST}`)).toEqual([{
    kind: 'Ldap', name: 'North directory', secret: 'secret',
    settings: { ...LDAP.settings, sessionMinutes: null },
  }]);
});

test('a change keeps the stored secret as long as the address stays', async () => {
  let current = OIDC;
  const server = administration([], {
    [`GET ${LIST}`]: () => [current], [`GET ${LIST}/${OIDC.id}/events`]: () => [], [`GET ${LIST}/${OIDC.id}/identities`]: () => [],
    [`PUT ${LIST}/${OIDC.id}`]: () => { current = { ...OIDC, name: 'Entra', revision: 5, isTested: false }; return current; },
  });
  const { user } = await openApp(at(OIDC), server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await user.clear(name);
  await user.type(name, 'Entra');
  await user.click(screen.getByRole('button', { name: 'Save' }));

  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(server.sent(`PUT ${LIST}/${OIDC.id}`)).toEqual([{ name: 'Entra', settings: OIDC.settings, secret: null, revision: 4 }]);
  expect(await screen.findByText('Not tested')).toBeInTheDocument();
});

test('another address needs the secret again', async () => {
  const server = administration([OIDC]);
  const { user } = await openApp(at(OIDC), server);
  await user.type(await screen.findByRole('textbox', { name: /^Issuer address/ }), '.example');
  await user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(screen.getByLabelText(/^Client secret/)).toHaveAccessibleDescription(/Fill in this field\./));
  expect(screen.getByText('Enter the secret again after a change of the address.')).toBeInTheDocument();
  expect(server.sent(`PUT ${LIST}/${OIDC.id}`)).toHaveLength(0);
});

test('a failed test names the reason', async () => {
  const server = administration([OIDC], { [`POST ${LIST}/${OIDC.id}/test`]: { passed: false, code: 'issuer_mismatch', sample: null } });
  const { user } = await openApp(at(OIDC), server);
  await user.click(await screen.findByRole('button', { name: 'Run the test' }));
  await expectAlert('The provider reports another issuer address.');
});

test('a test waits until the changed settings are saved', async () => {
  const server = administration([LDAP]);
  const { user } = await openApp(at(LDAP), server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  const start = screen.getByRole('button', { name: 'Run the test' });
  await user.type(name, 'x');
  expect(await screen.findByText('Save the changes above first. The test uses the saved settings.')).toBeInTheDocument();
  expect(start).toHaveAttribute('aria-disabled', 'true');
  await user.type(screen.getByRole('textbox', { name: /^User name for a preview/ }), 'can{Enter}');
  expect(server.sent(`POST ${LIST}/${LDAP.id}/test`)).toHaveLength(0);
  await user.type(name, '{Backspace}');
  await waitFor(() => expect(start).not.toHaveAttribute('aria-disabled'));
});

test('a passed test of a directory shows a preview of a person', async () => {
  const sample = { subjectId: 'e7a1', email: 'can@north.test', displayName: 'Can Demir' };
  const server = administration([LDAP], { [`POST ${LIST}/${LDAP.id}/test`]: { passed: true, code: null, sample } });
  const { user } = await openApp(at(LDAP), server);
  await user.type(await screen.findByRole('textbox', { name: /^User name for a preview/ }), 'can');
  await user.click(screen.getByRole('button', { name: 'Run the test' }));

  expect(await screen.findByText('The test has passed.')).toBeInTheDocument();
  expect(screen.getByText('Can Demir')).toBeInTheDocument();
  expect(server.sent(`POST ${LIST}/${LDAP.id}/test`)).toEqual([{ sampleLogin: 'can' }]);
});

test('a connection is turned on, and turned off only after a question', async () => {
  let isEnabled = false;
  const server = administration([], {
    [`GET ${LIST}`]: () => [{ ...OIDC, isEnabled }], [`GET ${LIST}/${OIDC.id}/events`]: () => [], [`GET ${LIST}/${OIDC.id}/identities`]: () => [],
    [`POST ${LIST}/${OIDC.id}/enable`]: () => { isEnabled = true; return undefined; },
    [`POST ${LIST}/${OIDC.id}/disable`]: () => { isEnabled = false; return undefined; },
  });
  const { user } = await openApp(at(OIDC), server);
  await user.click(await screen.findByRole('button', { name: 'Turn on' }));
  await user.click(await screen.findByRole('button', { name: 'Turn off' }));
  const question = await screen.findByRole('alertdialog');
  expect(question).toHaveTextContent('Members can no longer sign in with North Entra.');
  expect(server.sent(`POST ${LIST}/${OIDC.id}/disable`)).toHaveLength(0);
  await user.click(within(question).getByRole('button', { name: 'Turn off' }));
  expect(await screen.findByRole('button', { name: 'Turn on' })).toBeInTheDocument();
});

test('a connection that has not passed a test cannot be turned on', async () => {
  const server = administration([{ ...OIDC, isTested: false }], { [`POST ${LIST}/${OIDC.id}/enable`]: problem(409, 'provider.not_tested') });
  const { user } = await openApp(at(OIDC), server);
  await user.click(await screen.findByRole('button', { name: 'Turn on' }));
  await expectAlert('test');
});

test('domains are added, chosen as default and removed', async () => {
  const server = administration([{ ...LDAP, domains: [{ domain: 'north.test', isDefault: false, isVerified: false }] }], {
    [`PUT ${LIST}/${LDAP.id}/domains/clinic.test`]: () => undefined,
    [`PUT ${LIST}/${LDAP.id}/domains/north.test`]: problem(409, 'provider.domain_has_default'),
    [`DELETE ${LIST}/${LDAP.id}/domains/north.test`]: () => undefined,
  });
  const { user } = await openApp(at(LDAP), server);
  await user.type(await screen.findByRole('textbox', { name: /^Domain/ }), 'clinic.test');
  await user.click(screen.getByRole('button', { name: 'Add the domain' }));
  await waitFor(() => expect(server.sent(`PUT ${LIST}/${LDAP.id}/domains/clinic.test`)).toEqual([{ isDefault: false }]));
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Domain/ })).toHaveValue(''));

  expect(screen.getByText('Not verified')).toBeInTheDocument();
  await user.click(screen.getByRole('checkbox', { name: /Offer first for this domain/ }));
  await expectAlert('default');

  await user.click(screen.getByRole('button', { name: 'Remove north.test' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Remove north.test' }));
  await waitFor(() => expect(server.sent(`DELETE ${LIST}/${LDAP.id}/domains/north.test`)).toHaveLength(1));
});

test('sessions end, a member is disconnected, and the history is shown', async () => {
  const person = {
    id: '0199b3a0-0000-7000-8000-0000000000d1', userId: '0199b3a0-0000-7000-8000-0000000000a2', displayName: 'Can Demir',
    email: 'can@north.test', subjectId: 'e7a1', createdAt: '2026-12-20T08:00:00Z',
  };
  let people = [person];
  const server = administration([LDAP], {
    [`GET ${LIST}/${LDAP.id}/identities`]: () => people,
    [`GET ${LIST}/${LDAP.id}/events`]: () => [
      { id: '1', action: 'provider.test_passed', actorUserId: null, occurredAt: '2026-12-24T09:00:00Z' },
      { id: '2', action: 'something.new', actorUserId: null, occurredAt: '2026-12-24T08:00:00Z' },
    ],
    [`DELETE ${LIST}/${LDAP.id}/identities/${person.id}`]: () => { people = []; return undefined; },
    [`POST ${LIST}/${LDAP.id}/end-sessions`]: { ended: 3 },
  });
  const { user } = await openApp(at(LDAP), server);
  expect(await screen.findByText('Test passed')).toBeInTheDocument();
  expect(screen.getByText('something.new')).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'End all sessions' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'End all sessions' }));
  expect(await screen.findByText('3 sessions have ended.')).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Disconnect Can Demir' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Disconnect Can Demir' }));
  expect(await screen.findByText('No member is connected.')).toBeInTheDocument();
});

test('a waiting person is connected to a member by email address', async () => {
  const request = {
    id: '0199b3a0-0000-7000-8000-0000000000e1', providerId: OIDC.id, providerName: 'North Entra', subjectId: 's-1',
    email: 'c.demir@north.test', displayName: 'Can Demir', expiresAt: '2026-12-31T08:00:00Z',
  };
  let requests = [request];
  const server = administration([OIDC], {
    [`GET ${ORG}/link-requests`]: () => requests,
    [`POST ${ORG}/link-requests/${request.id}/approve`]: () => { requests = []; return undefined; },
  });
  const { user } = await openApp('/admin/authentication', server);
  const waiting = await screen.findByRole('form', { name: 'Can Demir with North Entra' });
  const email = within(waiting).getByRole('textbox', { name: /^Email address of the member/ });
  expect(email).toHaveValue('');
  await user.type(email, 'can@north.test');
  await user.click(within(waiting).getByRole('button', { name: 'Approve' }));

  await waitFor(() => expect(screen.queryByRole('form', { name: 'Can Demir with North Entra' })).toBeNull());
  expect(server.sent(`POST ${ORG}/link-requests/${request.id}/approve`)).toEqual([{ email: 'can@north.test' }]);
  expect(await screen.findByText('Can Demir is connected now.')).toBeInTheDocument();
});

test('a waiting person is turned away after a question', async () => {
  const request = {
    id: '0199b3a0-0000-7000-8000-0000000000e2', providerId: OIDC.id, providerName: 'North Entra', subjectId: 's-2',
    email: null, displayName: 'Can Demir', expiresAt: '2026-12-31T08:00:00Z',
  };
  const route = `POST ${ORG}/link-requests/${request.id}/reject`;
  let requests = [request];
  const server = administration([OIDC], { [`GET ${ORG}/link-requests`]: () => requests, [route]: () => { requests = []; return undefined; } });
  const { user } = await openApp('/admin/authentication', server);
  await user.click(await screen.findByRole('button', { name: 'Reject: Can Demir' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(server.sent(route)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Reject: Can Demir' }));

  expect(await screen.findByText('The request of Can Demir is rejected.')).toBeInTheDocument();
  expect(server.sent(route)).toHaveLength(1);
});

test('a change by somebody else is reported, and the current version can be loaded', async () => {
  let current = OIDC;
  const server = administration([], {
    [`GET ${LIST}`]: () => [current], [`GET ${LIST}/${OIDC.id}/events`]: () => [], [`GET ${LIST}/${OIDC.id}/identities`]: () => [],
    [`PUT ${LIST}/${OIDC.id}`]: problem(409, 'version.conflict'),
  });
  const { user } = await openApp(at(OIDC), server);
  await screen.findByRole('textbox', { name: /^Name/ });
  current = { ...OIDC, name: 'Changed elsewhere', revision: 9 };
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  await user.click(screen.getByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Name/ })).toHaveValue('Changed elsewhere'));
});

test('a session length that is not a whole number is not sent', async () => {
  const server = administration([OIDC]);
  const { user } = await openApp(at(OIDC), server);
  await user.type(await screen.findByLabelText(/^Longest session/), '1.5{Enter}');
  await waitFor(() => expect(screen.getByLabelText(/^Longest session/)).toBeInvalid());
  await user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(server.sent(`PUT ${LIST}/${OIDC.id}`)).toHaveLength(0);
});

test('a provider connection shows the addresses that the provider must know', async () => {
  await openApp(at(OIDC), administration([OIDC]));
  expect(await screen.findByText(`${window.location.origin}/api/v1/auth/oidc/${OIDC.id}/callback`)).toBeInTheDocument();
  expect(screen.getByText(`${window.location.origin}/api/v1/auth/oidc/${OIDC.id}/backchannel-logout`)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Copy: Return address after sign-in' })).toBeInTheDocument();
});

// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { leaveTo } from '../../leave';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../leave', () => ({ leaveTo: vi.fn() }));
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));

const DIRECTORY = { id: '0199b3a0-0000-7000-8000-0000000000b1', kind: 'Ldap', name: 'Campus directory' };
const CLOUD = { id: '0199b3a0-0000-7000-8000-0000000000b2', kind: 'Oidc', name: 'Campus ID' };
const PLAIN = { hasPassword: true, mfaEnabled: false, recoveryCodesLeft: 0 };
const PROTECTED = { hasPassword: true, mfaEnabled: true, recoveryCodesLeft: 8 };

const serverWith = (security: Handler | object, more: Record<string, Handler | object> = {}) => new FakeApi({
  'GET /me': account(),
  'GET /profile/security': security,
  'GET /profile/identities': [],
  'POST /auth/providers/discover': { providers: [] },
  ...more,
});

test('the password can be changed, and the person learns what happened', async () => {
  const server = serverWith(PLAIN, { 'PUT /profile/password': () => undefined });
  const { user } = await openApp('/profile/security', server);

  await user.type(await screen.findByLabelText(/^Current password/), 'old password');
  await user.type(screen.getByLabelText(/^New password/), 'a new long password');
  await user.click(screen.getByRole('button', { name: 'Change password' }));

  expect(await screen.findByText('Your password is changed. Your other sessions have ended.')).toBeInTheDocument();
  expect(server.sent('PUT /profile/password')).toEqual([
    { currentPassword: 'old password', newPassword: 'a new long password', code: null, recoveryCode: null },
  ]);
  expect(screen.getByLabelText(/^New password/)).toHaveValue('');
});

test('a refused password is explained at its field', async () => {
  const server = serverWith(PLAIN, {
    'PUT /profile/password': problem(422, 'validation.failed', { errors: { newPassword: ['too_short'] } }),
  });
  const { user } = await openApp('/profile/security', server);
  await user.type(await screen.findByLabelText(/^Current password/), 'old password');
  const field = screen.getByLabelText(/^New password/);
  await user.type(field, 'short');
  await user.click(screen.getByRole('button', { name: 'Change password' }));

  await waitFor(() => expect(field).toHaveAccessibleDescription(/This password is too short\./));
  await waitFor(() => expect(field).toHaveFocus());
});

test('two-step sign-in is turned on with the app, and the recovery codes are shown once', async () => {
  let isOn = false;
  const server = serverWith(() => (isOn ? { ...PROTECTED, recoveryCodesLeft: 2 } : PLAIN), {
    'POST /profile/mfa/setup': { key: 'ABCD EFGH', uri: 'otpauth://totp/ProteoFM:ada?secret=ABCDEFGH' },
    'POST /profile/mfa/enable': () => { isOn = true; return { recoveryCodes: ['one-1', 'two-2'] }; },
  });
  const { user, address } = await openApp('/profile/security', server);

  await user.click(await screen.findByRole('button', { name: 'Turn on two-step sign-in' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old password');
  await user.click(screen.getByRole('button', { name: 'Turn on two-step sign-in' }));

  expect(await screen.findByText('ABCD EFGH')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the app on this device' })).toHaveAttribute('href', 'otpauth://totp/ProteoFM:ada?secret=ABCDEFGH');
  await user.type(screen.getByLabelText(/^Code from your authenticator app/), '123456');
  await user.click(screen.getByRole('button', { name: 'Turn on' }));

  expect(await screen.findByText('one-1')).toBeInTheDocument();
  expect(server.sent('POST /profile/mfa/setup')).toEqual([{ password: 'old password', code: null, recoveryCode: null }]);
  expect(server.sent('POST /profile/mfa/enable')).toEqual([{ code: '123456' }]);

  await user.click(screen.getByRole('button', { name: 'Copy the codes' }));
  expect(await screen.findByText('Copied.')).toBeInTheDocument();
  await expect(navigator.clipboard.readText()).resolves.toBe('one-1\ntwo-2');
  await user.click(screen.getByRole('button', { name: 'Save the codes as a file' }));
  expect(saveFile).toHaveBeenCalledWith(expect.any(Blob), 'recovery-codes.txt');

  // The codes are never shown again, so the page is not left without a question.
  await user.click(screen.getByRole('link', { name: 'Personal data' }));
  await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Cancel' }));
  expect(address()).toBe('/profile/security');

  await user.click(screen.getByRole('button', { name: 'I have stored the codes' }));
  expect(screen.queryByText('one-1')).toBeNull();
  expect(await screen.findByText('2 recovery codes are left.')).toBeInTheDocument();
});

test('turning two-step sign-in off needs the password and a code', async () => {
  let isOn = true;
  const server = serverWith(() => (isOn ? PROTECTED : PLAIN), { 'POST /profile/mfa/disable': () => { isOn = false; return undefined; } });
  const { user } = await openApp('/profile/security', server);

  await user.click(await screen.findByRole('button', { name: 'Turn off two-step sign-in' }));
  const form = within(await screen.findByRole('form', { name: 'Confirm that it is you' }));
  await user.type(form.getByLabelText(/^Password/), 'old password');
  await user.type(form.getByLabelText(/^Code from your authenticator app/), '123456');
  await user.click(form.getByRole('button', { name: 'Turn off two-step sign-in' }));

  expect(await screen.findByText('Two-step sign-in is off.')).toBeInTheDocument();
  expect(screen.getByText('Two-step sign-in is turned off now.')).toBeInTheDocument();
  expect(server.sent('POST /profile/mfa/disable')).toEqual([{ password: 'old password', code: '123456', recoveryCode: null }]);
});

test('an account without a password is not offered what needs one', async () => {
  await openApp('/profile/security', serverWith({ hasPassword: false, mfaEnabled: false, recoveryCodesLeft: 0 }));

  expect(await screen.findByText(/This account has no password here\./)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Turn on two-step sign-in' })).toBeNull();
});

test('a directory account is connected with both passwords', async () => {
  const linked = { id: '0199b3a0-0000-7000-8000-0000000000c1', providerId: DIRECTORY.id, providerName: DIRECTORY.name, createdAt: '2026-12-24T09:00:00Z' };
  let isLinked = false;
  const route = `POST /profile/identities/${DIRECTORY.id}/ldap`;
  const server = serverWith(PLAIN, {
    'GET /profile/identities': () => (isLinked ? [linked] : []),
    'POST /auth/providers/discover': { providers: [DIRECTORY] },
    [route]: () => { isLinked = true; return undefined; },
  });
  const { user } = await openApp('/profile/security', server);

  await user.click(await screen.findByRole('button', { name: 'Connect Campus directory' }));
  await user.type(await screen.findByLabelText(/^User name/), 'ada');
  await user.type(screen.getByLabelText(/^Password for Campus directory/), 'directory password');
  await user.type(screen.getByLabelText(/^Password(?! for)/), 'old password');
  await user.click(screen.getByRole('button', { name: 'Connect Campus directory' }));

  expect(await screen.findByText('The sign-in is connected.')).toBeInTheDocument();
  expect(screen.getByText('Connected on Dec 24, 2026')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Connect Campus directory' })).toBeNull();
  expect(server.sent(route)).toEqual([
    { login: 'ada', directoryPassword: 'directory password', password: 'old password', code: null, recoveryCode: null },
  ]);
});

test('an identity provider is connected on its own page', async () => {
  const server = serverWith(PLAIN, {
    'POST /auth/providers/discover': { providers: [CLOUD] },
    [`POST /profile/identities/${CLOUD.id}`]: { redirectUrl: 'https://id.north.test/authorize?x=1' },
  });
  const { user } = await openApp('/profile/security', server);

  await user.click(await screen.findByRole('button', { name: 'Connect Campus ID' }));
  await user.type(await screen.findByLabelText(/^Password/), 'old password');
  await user.click(screen.getByRole('button', { name: 'Connect Campus ID' }));

  await waitFor(() => expect(leaveTo).toHaveBeenCalledWith('https://id.north.test/authorize?x=1'));
});

test('a connected sign-in is removed after a question', async () => {
  const id = '0199b3a0-0000-7000-8000-0000000000c1';
  let isLinked = true;
  const server = serverWith(PLAIN, {
    'GET /profile/identities': () => (isLinked ? [{ id, providerId: CLOUD.id, providerName: CLOUD.name, createdAt: '2026-12-24T09:00:00Z' }] : []),
    [`DELETE /profile/identities/${id}`]: () => { isLinked = false; return undefined; },
  });
  const { user } = await openApp('/profile/security', server);

  await user.click(await screen.findByRole('button', { name: 'Disconnect Campus ID' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(server.sent(`DELETE /profile/identities/${id}`)).toHaveLength(0);
  await user.click(question.getByRole('button', { name: 'Disconnect Campus ID' }));

  expect(await screen.findByText('No sign-in is connected.')).toBeInTheDocument();
});

test('a refusal of the identity provider is explained after the return', async () => {
  await openApp('/profile/security?error=auth.identity_linked_elsewhere', serverWith(PLAIN));
  await expectAlert("This sign-in is connected to another account.");
});

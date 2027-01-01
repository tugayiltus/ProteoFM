// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';

const DIRECTORY = { id: '0199b3a0-0000-7000-8000-0000000000b1', kind: 'Ldap', name: 'Campus directory' };
const CLOUD = { id: '0199b3a0-0000-7000-8000-0000000000b2', kind: 'Oidc', name: 'Campus ID' };

/** A server with a sign-in route that starts a session when `check` returns nothing. */
function serverWith(route: string, check: Handler = () => undefined, providers: object[] = []) {
  let isSignedIn = false;
  return new FakeApi({
    'GET /me': () => (isSignedIn ? account() : problem(401, 'auth.required')),
    'POST /auth/providers/discover': { providers },
    [route]: (body, path) => {
      const refusal = check(body, path);
      isSignedIn = refusal === undefined;
      return refusal;
    },
  });
}

type App = Awaited<ReturnType<typeof openApp>>;

async function identify(app: App) {
  await app.user.type(await screen.findByRole('textbox', { name: /Organization/ }), 'north');
  await app.user.type(screen.getByRole('textbox', { name: /Email address/ }), 'ada@north.test');
  await app.user.click(screen.getByRole('button', { name: 'Continue' }));
}

test('a person signs in with a password and comes back to the wanted page', async () => {
  const server = serverWith('POST /auth/local/sign-in');
  const app = await openApp('/sign-in?next=%2Fmenu', server);
  await identify(app);

  await app.user.type(await screen.findByLabelText(/^Password/), 'a long password');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await screen.findByRole('heading', { level: 1, name: 'Menu' });
  expect(app.address()).toBe('/menu');
  expect(server.sent('POST /auth/local/sign-in')).toEqual([
    { organization: 'north', email: 'ada@north.test', password: 'a long password', code: null, recoveryCode: null },
  ]);
});

test('an address outside of the app is never opened after the sign-in', async () => {
  const app = await openApp('/sign-in?next=%2F%2Fevil.test%2Fx', serverWith('POST /auth/local/sign-in'));
  await identify(app);
  await app.user.type(await screen.findByLabelText(/^Password/), 'a long password');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await screen.findByRole('heading', { level: 1, name: 'Overview' });
  expect(app.address()).toBe('/');
});

test('empty fields are named, and the first one gets the focus', async () => {
  const app = await openApp('/sign-in', new FakeApi());
  await app.user.click(await screen.findByRole('button', { name: 'Continue' }));

  const organization = screen.getByRole('textbox', { name: /Organization/ });
  await waitFor(() => expect(organization).toHaveFocus());
  expect(organization).toBeInvalid();
  expect(organization).toHaveAccessibleDescription(/Fill in this field\./);

  await app.user.type(organization, 'n');
  expect(organization).toBeValid();
});

test('a wrong password is reported without saying what was wrong', async () => {
  const app = await openApp('/sign-in', serverWith('POST /auth/local/sign-in', () => problem(401, 'auth.invalid_credentials')));
  await identify(app);
  await app.user.type(await screen.findByLabelText(/^Password/), 'wrong');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await expectAlert('The details are not correct.');
});

test('too many attempts name the time to wait', async () => {
  const app = await openApp('/sign-in', serverWith('POST /auth/local/sign-in', () => problem(429, 'rate_limited', {}, { 'Retry-After': '120' })));
  await identify(app);
  await app.user.type(await screen.findByLabelText(/^Password/), 'wrong');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await expectAlert('Too many attempts. Try again in 120 seconds.');
});

test('an account with two steps is asked for the code', async () => {
  const server = serverWith('POST /auth/local/sign-in', (body) =>
    ((body as { code: string | null }).code === null ? problem(401, 'auth.mfa_required') : undefined));
  const app = await openApp('/sign-in', server);
  await identify(app);
  await app.user.type(await screen.findByLabelText(/^Password/), 'a long password');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  const code = await screen.findByLabelText(/^Code from your authenticator app/);
  expect(alertText()).toBe('');
  await app.user.type(code, '123456');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await screen.findByRole('heading', { level: 1, name: 'Overview' });
  expect(server.sent('POST /auth/local/sign-in').at(-1)).toMatchObject({ password: 'a long password', code: '123456', recoveryCode: null });
});

test('a recovery code replaces the code of the app', async () => {
  const server = serverWith('POST /auth/local/sign-in', (body) =>
    ((body as { recoveryCode: string | null }).recoveryCode === null ? problem(401, 'auth.mfa_required') : undefined));
  const app = await openApp('/sign-in', server);
  await identify(app);
  await app.user.type(await screen.findByLabelText(/^Password/), 'a long password');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));
  await app.user.click(await screen.findByRole('button', { name: 'Use a recovery code' }));

  await app.user.type(await screen.findByLabelText(/^Recovery code/), 'abcd-efgh');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await screen.findByRole('heading', { level: 1, name: 'Overview' });
  expect(server.sent('POST /auth/local/sign-in').at(-1)).toMatchObject({ code: null, recoveryCode: 'abcd-efgh' });
});

test('a directory takes its own user name and password, and the second step', async () => {
  const route = `POST /auth/ldap/${DIRECTORY.id}/sign-in`;
  const server = serverWith(route, (body) =>
    ((body as { code: string | null }).code === null ? problem(401, 'auth.mfa_required') : undefined), [DIRECTORY]);
  const app = await openApp('/sign-in', server);
  await identify(app);

  await app.user.click(await screen.findByRole('button', { name: 'Continue with Campus directory' }));
  await app.user.type(await screen.findByLabelText(/^User name/), 'ada');
  await app.user.type(screen.getByLabelText(/^Password for Campus directory/), 'directory password');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));
  await app.user.type(await screen.findByLabelText(/^Code from your authenticator app/), '123456');
  await app.user.click(screen.getByRole('button', { name: 'Sign in' }));

  await screen.findByRole('heading', { level: 1, name: 'Overview' });
  expect(server.sent(route).at(-1)).toEqual({ login: 'ada', password: 'directory password', code: '123456', recoveryCode: null });
});

test('an identity provider is opened by the browser itself', async () => {
  const app = await openApp('/sign-in?next=%2Fmenu', serverWith('POST /auth/local/sign-in', undefined, [CLOUD]));
  await identify(app);

  expect(await screen.findByRole('link', { name: 'Continue with Campus ID' }))
    .toHaveAttribute('href', `/api/v1/auth/oidc/${CLOUD.id}/challenge?returnUrl=%2Fmenu`);
  expect(screen.getByLabelText(/^Password/)).toBeInTheDocument();
});

test('a refusal of the identity provider is explained after the return', async () => {
  await openApp('/sign-in?error=auth.identity_not_linked', new FakeApi());
  await expectAlert('This sign-in is not connected to an account yet.');
});

test('the language can be changed before the sign-in and is remembered', async () => {
  const app = await openApp('/sign-in', new FakeApi());
  await app.user.click(await screen.findByRole('combobox', { name: 'Language' }));
  // jsdom has no popovers, so the open list counts as hidden there.
  await app.user.click(await screen.findByRole('option', { name: 'Français', hidden: true }));

  await screen.findByRole('heading', { level: 1, name: 'Se connecter' });
  expect(window.localStorage.getItem('proteofm.locale')).toBe('fr');
});

test('a correction of who signs in starts from what was entered', async () => {
  const app = await openApp('/sign-in', serverWith('POST /auth/local/sign-in'));
  await identify(app);
  await app.user.click(await screen.findByRole('button', { name: 'Change' }));
  expect(await screen.findByRole('textbox', { name: /Organization/ })).toHaveValue('north');
  expect(screen.getByRole('textbox', { name: /Email address/ })).toHaveValue('ada@north.test');
});

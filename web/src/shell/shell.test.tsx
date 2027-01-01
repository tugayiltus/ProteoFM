// @vitest-environment jsdom
import { act, screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../test/alerts';
import { FakeApi, problem } from '../../test/fakeApi';
import { openApp } from '../../test/openApp';
import { account, administrator, memberOfTwo, WHOLE_ORGANIZATION } from '../../test/people';
import { openGroup } from '../../test/queries';
import en from '../i18n/locales/en.json';
import { leaveTo } from '../leave';
import { entryOf, navigationFor } from './navigation';

vi.mock('../leave', () => ({ leaveTo: vi.fn() }));

const page = (name: string) => screen.findByRole('heading', { level: 1, name });
const navigation = async () => within((await screen.findAllByRole('navigation'))[0] as HTMLElement);

test('somebody without a session comes to the sign-in page and keeps the address', async () => {
  const app = await openApp('/profile/security?tab=a', new FakeApi());

  await page('Sign in');
  expect(app.address()).toBe('/sign-in?next=%2Fprofile%2Fsecurity%3Ftab%3Da');
});

test('a signed-in person sees the overview of the organization', async () => {
  await openApp('/', new FakeApi({ 'GET /me': account() }));

  await page('Overview');
  expect(screen.getByText('You are working in North Campus.')).toBeInTheDocument();
  await waitFor(() => expect(document.title).toBe('Overview · ProteoFM'));
});

test('the navigation marks the current page and moves the focus to the new heading', async () => {
  const app = await openApp('/', new FakeApi({ 'GET /me': account() }));
  await page('Overview');
  const links = await navigation();
  expect(links.getByRole('link', { name: 'Overview' })).toHaveAttribute('aria-current', 'page');

  await app.user.click(links.getByRole('link', { name: 'Menu' }));

  const heading = await page('Menu');
  await waitFor(() => expect(heading).toHaveFocus());
});

test('a long menu opens the group of the page only', async () => {
  const person = account({ permissions: WHOLE_ORGANIZATION });
  await openApp('/profile/security', new FakeApi({ 'GET /me': person }));
  await page('Security');
  const menu = await navigation();
  expect(menu.getByRole('button', { name: 'Account' })).toHaveAttribute('aria-expanded', 'true');
  expect(menu.getByRole('link', { name: 'Security' })).toHaveAttribute('aria-current', 'page');
  for (const { title } of navigationFor(person).filter(({ title }) => title !== 'main' && title !== 'account')) {
    expect(menu.getByRole('button', { name: en.nav[title] })).toHaveAttribute('aria-expanded', 'false');
  }

  expect(menu.queryByRole('link', { name: 'Members' })).toBeNull();
});

test('a group opens by keyboard, and stays open when a page of another group is opened', async () => {
  const app = await openApp('/', new FakeApi({ 'GET /me': account({ permissions: WHOLE_ORGANIZATION }) }));
  await page('Overview');
  const menu = await navigation();
  const upkeep = menu.getByRole('button', { name: 'Assets and upkeep' });
  act(() => upkeep.focus());
  await app.user.keyboard('{Enter}');
  expect(upkeep).toHaveAttribute('aria-expanded', 'true');
  expect(menu.getByRole('link', { name: 'Assets' })).toBeInTheDocument();

  await openGroup(app.user, 'Account');
  await app.user.click(menu.getByRole('link', { name: 'Profile' }));
  await page('Profile');
  expect(upkeep).toHaveAttribute('aria-expanded', 'true');

  await app.user.click(upkeep);
  expect(upkeep).toHaveAttribute('aria-expanded', 'false');
  expect(menu.queryByRole('link', { name: 'Assets' })).toBeNull();
});

test('a page that is opened from another place opens its group', async () => {
  const app = await openApp('/', new FakeApi({ 'GET /me': account({ permissions: WHOLE_ORGANIZATION }) }));
  await page('Overview');
  const menu = await navigation();
  expect(menu.getByRole('button', { name: 'Account' })).toHaveAttribute('aria-expanded', 'false');
  await act(() => app.router.navigate('/profile/security'));
  await page('Security');
  expect(menu.getByRole('link', { name: 'Security' })).toHaveAttribute('aria-current', 'page');
});

test('a short menu starts with every group open', async () => {
  await openApp('/', new FakeApi({ 'GET /me': account() }));
  await page('Overview');
  expect((await navigation()).getByRole('link', { name: 'Security' })).toBeInTheDocument();
});

test('a page below an entry of the menu leaves that entry marked', () => {
  const reader = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ViewReports', facilityIds: null }] });
  const groups = navigationFor(reader);
  expect(entryOf(groups, '/work-orders/0199b3a0-0000-7000-8000-0000000000f1')).toBe('/work-orders');
  expect(entryOf(groups, '/reports/work-orders')).toBe('/reports/work-orders');
  expect(entryOf(groups, '/profile/security')).toBe('/profile/security');
  expect(entryOf(groups, '/nowhere')).toBeUndefined();
});

test('a page that is reached from the page of an entry leaves that entry marked', () => {
  const planner = navigationFor(account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ViewStock', facilityIds: null }] }));
  expect(entryOf(planner, '/stock/slow')).toBe('/warehouses');
  expect(entryOf(planner, '/cleaning/programs/new')).toBe('/cleaning/rounds');
  expect(entryOf(planner, '/security/routes')).toBe('/security/patrols');
  // The menu of this person has no costs.
  expect(entryOf(planner, '/budgets')).toBeUndefined();
});

test('the menu is divided by subject, and a subject without pages is left out', async () => {
  await openApp('/menu', new FakeApi({ 'GET /me': account({ permissions: [{ permission: 'ViewAssets', facilityIds: null }] }) }));
  await page('Menu');
  const pages = within(screen.getByRole('main'));
  expect(pages.getByRole('heading', { level: 2, name: 'Assets and upkeep' })).toBeInTheDocument();
  expect(pages.queryByRole('heading', { level: 2, name: 'Stock, purchases and costs' })).toBeNull();
});

test('only somebody who manages the organization finds the administration', async () => {
  await openApp('/menu', new FakeApi({ 'GET /me': account() }));
  await page('Menu');
  expect(screen.queryAllByRole('link', { name: 'Sign-in connections' })).toEqual([]);
});

test('an administrator finds the administration', async () => {
  await openApp('/menu', new FakeApi({ 'GET /me': administrator() }));
  await page('Menu');
  expect(screen.getAllByRole('link', { name: 'Sign-in connections' }).length).toBeGreaterThan(0);
});

test('the choice of an organization is offered to members of several only', async () => {
  await openApp('/menu', new FakeApi({ 'GET /me': memberOfTwo() }));
  await page('Menu');
  expect(screen.getAllByRole('link', { name: 'Organizations' }).length).toBeGreaterThan(0);
});

test('the language of the person wins over the language of the organization', async () => {
  const person = account();
  await openApp('/', new FakeApi({ 'GET /me': account({ user: { ...person.user, locale: 'tr' } }) }));

  await page('Genel bakış');
  await waitFor(() => expect(document.documentElement.lang).toBe('tr'));
});

test('signing out ends the session and opens the sign-in page', async () => {
  let isSignedIn = true;
  const server = new FakeApi({
    'GET /me': () => (isSignedIn ? account() : problem(401, 'auth.required')),
    'POST /auth/sign-out': () => { isSignedIn = false; return undefined; },
  });
  const app = await openApp('/profile/security', server.on({ 'GET /profile/security': { hasPassword: true, mfaEnabled: false, recoveryCodesLeft: 0 }, 'GET /profile/identities': [] }));
  await page('Security');

  await app.user.click((await screen.findAllByRole('button', { name: 'Sign out' }))[0] as HTMLElement);

  await page('Sign in');
  expect(app.address()).toBe('/sign-in');
  expect(server.sent('POST /auth/sign-out')).toHaveLength(1);
});

test('signing out from an identity provider goes on to its own sign-out page', async () => {
  const id = '0199b3a0-0000-7000-8000-0000000000b1';
  const server = new FakeApi({
    'GET /me': account({ provider: { id, kind: 'Oidc', name: 'Campus ID' } }),
    [`POST /auth/oidc/${id}/logout`]: { logoutUrl: 'https://id.north.test/logout?client_id=x' },
  });
  const app = await openApp('/', server);
  await page('Overview');

  await app.user.click((await screen.findAllByRole('button', { name: 'Sign out' }))[0] as HTMLElement);

  await waitFor(() => expect(leaveTo).toHaveBeenCalledWith('https://id.north.test/logout?client_id=x'));
});

test('a session that ends during the work leads to the sign-in page', async () => {
  const server = new FakeApi({ 'GET /me': account(), 'GET /profile/security': problem(401, 'auth.required'), 'GET /profile/identities': problem(401, 'auth.required') });
  const app = await openApp('/profile/security', server);

  await page('Sign in');
  expect(app.address()).toBe('/sign-in?next=%2Fprofile%2Fsecurity');
});

test('a server that does not answer can be asked again', async () => {
  let isDown = true;
  const app = await openApp('/', new FakeApi({ 'GET /me': () => (isDown ? problem(503, 'server.error') : account()) }));
  await expectAlert('The server has a problem.');

  isDown = false;
  await app.user.click(screen.getByRole('button', { name: 'Try again' }));

  await page('Overview');
});

test('an unknown address has its own page', async () => {
  await openApp('/nowhere', new FakeApi({ 'GET /me': account() }));
  await page('Page not found');
});

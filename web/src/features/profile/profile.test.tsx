// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, memberOfTwo, NORTH, SOUTH } from '../../../test/people';

const PROFILE = { displayName: 'Ada Yılmaz', email: 'ada@north.test', locale: null, timeZone: null, version: 3 };

// jsdom has no popovers, so an open list counts as hidden there.
const option = (name: string) => screen.findByRole('option', { name, hidden: true });

test('the profile is saved with the version that was read, and the language follows at once', async () => {
  let saved = PROFILE as object;
  const person = account();
  const server = new FakeApi({
    'GET /me': () => account({ user: { ...person.user, locale: (saved as { locale: string | null }).locale } }),
    'GET /profile': () => saved,
    'PUT /profile': (body) => { saved = { ...PROFILE, ...(body as object), version: 4 }; return saved; },
  });
  const { user } = await openApp('/profile', server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await user.clear(name);
  await user.type(name, 'Ada Demir');
  await user.click(screen.getByRole('combobox', { name: /^Language/ }));
  await user.click(await option('Türkçe'));
  await user.click(screen.getByRole('button', { name: 'Save' }));

  await screen.findByRole('heading', { level: 1, name: 'Profil' });
  expect(screen.getByText('Değişiklikleriniz kaydedildi.')).toBeInTheDocument();
  expect(server.sent('PUT /profile')).toEqual([{ displayName: 'Ada Demir', locale: 'tr', timeZone: null, version: 3 }]);
});

test('a change by somebody else is not overwritten', async () => {
  let current = PROFILE;
  const server = new FakeApi({ 'GET /me': account(), 'GET /profile': () => current, 'PUT /profile': problem(409, 'version.conflict') });
  const { user } = await openApp('/profile', server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await user.type(name, 'x');
  current = { ...PROFILE, displayName: 'Ada from elsewhere', version: 4 };
  await user.click(screen.getByRole('button', { name: 'Save' }));

  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Load the current version?' }));
  await user.click(question.getByRole('button', { name: 'Keep editing' }));
  expect(screen.getByRole('textbox', { name: /^Name/ })).toHaveValue('Ada Yılmazx');
  await user.click(screen.getByRole('button', { name: 'Load the current version' }));
  await user.click(question.getByRole('button', { name: 'Replace and load' }));
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Name/ })).toHaveValue('Ada from elsewhere'));
});

test('the choice beside the pages is saved at once and keeps what is typed in the profile', async () => {
  let current: Omit<typeof PROFILE, 'locale'> & { locale: string | null } = PROFILE;
  const person = account();
  const server = new FakeApi({
    'GET /me': () => account({ user: { ...person.user, locale: current.locale } }),
    'GET /profile': () => current,
    'PUT /profile/language': (body) => { current = { ...current, ...(body as { locale: string }), version: current.version + 1 }; return current; },
    'PUT /profile': (body) => { current = { ...current, ...(body as typeof current), version: current.version + 1 }; return current; },
  });
  const app = await openApp('/profile', server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await app.user.clear(name);
  await app.user.type(name, 'Ada Demir');
  await app.user.click(screen.getByRole('button', { name: 'Language: English' }));
  await app.user.click(await screen.findByRole('menuitemradio', { name: 'Türkçe', hidden: true }));

  await screen.findByRole('heading', { level: 1, name: 'Profil' });
  await waitFor(() => expect(screen.getByRole('combobox', { name: /^Dil/ })).toHaveTextContent('Türkçe'));
  expect(app.address()).toBe('/profile');
  expect(name).toBeInTheDocument();
  expect(name).toHaveValue('Ada Demir');
  expect(server.sent('PUT /profile/language')).toEqual([{ locale: 'tr' }]);

  await app.user.click(screen.getByRole('button', { name: 'Kaydet' }));
  await screen.findByText('Değişiklikleriniz kaydedildi.');
  expect(server.sent('PUT /profile')).toEqual([{ displayName: 'Ada Demir', locale: 'tr', timeZone: null, version: 4 }]);
});

test('a refused time zone is explained at its field', async () => {
  const server = new FakeApi({
    'GET /me': account(), 'GET /profile': PROFILE,
    'PUT /profile': problem(422, 'validation.failed', { errors: { timeZone: ['not_supported'] } }),
  });
  const { user } = await openApp('/profile', server);
  await user.click(await screen.findByRole('button', { name: 'Save' }));

  await waitFor(() => expect(screen.getByRole('button', { name: /^Time zone/ })).toHaveAccessibleDescription(/Choose a value from the list\./));
});

test('a member of several organizations changes to another one', async () => {
  let isSouth = false;
  const server = new FakeApi({
    'GET /me': () => memberOfTwo(isSouth ? { organization: { ...SOUTH, defaultLocale: 'en' } } : {}),
    'POST /auth/organization': () => { isSouth = true; return undefined; },
  });
  const app = await openApp('/organizations/select', server);
  expect(await screen.findByText('Current organization')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Open South Clinic' }));

  expect(await screen.findByText('You are working in South Clinic.')).toBeInTheDocument();
  expect(app.address()).toBe('/');
  expect(server.sent('POST /auth/organization')).toEqual([{ organizationId: SOUTH.id }]);
});

test('an organization with its own rules asks for a new sign-in', async () => {
  const server = new FakeApi({ 'GET /me': memberOfTwo(), 'POST /auth/organization': problem(403, 'auth.reauthentication_required') });
  const { user } = await openApp('/organizations/select', server);
  await user.click(await screen.findByRole('button', { name: 'Open South Clinic' }));

  expect(await screen.findByText('South Clinic asks you to sign in again.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Sign in to South Clinic' })).toHaveAttribute('href', '/sign-in?organization=south');
});

test('a failed change of the organization is reported', async () => {
  const server = new FakeApi({ 'GET /me': memberOfTwo(), 'POST /auth/organization': problem(404, 'organization.not_found') });
  const { user } = await openApp('/organizations/select', server);
  await user.click(await screen.findByRole('button', { name: 'Open South Clinic' }));
  await expectAlert('organization');
});

test('the date format and the first day are saved at once, each with the other choice', async () => {
  const PREFERENCES = `/orgs/${NORTH.id}/user-preferences`;
  const server = new FakeApi({ 'GET /me': account(), 'GET /profile': PROFILE, [`PUT ${PREFERENCES}`]: (body) => body as object });
  const { user } = await openApp('/profile', server);
  await user.click(await screen.findByRole('combobox', { name: 'Date format' }));
  await user.click(await option('Year, month, day (2026-12-31)'));
  expect(await screen.findByText('Your view is saved.')).toBeInTheDocument();
  expect(screen.getByRole('combobox', { name: 'Date format' })).toHaveTextContent('Year, month, day (2026-12-31)');
  await user.click(screen.getByRole('combobox', { name: 'First day of the week' }));
  await user.click(await option('Sunday'));

  await waitFor(() => expect(server.sent(`PUT ${PREFERENCES}`)).toEqual([
    { dateFormat: 'YearMonthDay', weekStart: 'Language' }, { dateFormat: 'YearMonthDay', weekStart: 'Sunday' },
  ]));
});

test('a view that could not be saved shows the stored choice again', async () => {
  const PREFERENCES = `/orgs/${NORTH.id}/user-preferences`;
  const server = new FakeApi({ 'GET /me': account(), 'GET /profile': PROFILE, [`PUT ${PREFERENCES}`]: problem(500, 'unexpected') });
  const { user } = await openApp('/profile', server);
  await user.click(await screen.findByRole('combobox', { name: 'First day of the week' }));
  await user.click(await option('Saturday'));

  await expectAlert('The request has failed. Try again.');
  expect(screen.getByRole('combobox', { name: 'First day of the week' })).toHaveTextContent('As usual in the language');
  expect(screen.queryByText('Your view is saved.')).toBeNull();
});

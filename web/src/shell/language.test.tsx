// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../test/fakeApi';
import { openApp } from '../../test/openApp';
import { account } from '../../test/people';

const KEEP = 'PUT /profile/language';
const STORE = 'proteofm.locale';

const heading = (name: string) => screen.findByRole('heading', { level: 1, name });
const speaking = (locale: string | null, defaultLocale = 'en') => {
  const person = account();
  return { ...person, user: { ...person.user, locale }, organization: { ...person.organization, defaultLocale } };
};

function server(locale: string | null, more: Record<string, Handler | Reply> = {}) {
  let version = 1;
  return new FakeApi({
    'GET /me': speaking(locale),
    [KEEP]: (body) => ({ displayName: 'Ada', email: null, timeZone: null, ...(body as object), version: ++version }),
    ...more,
  });
}

async function choose(user: Awaited<ReturnType<typeof openApp>>['user'], current: string, name: string) {
  await user.click(await screen.findByRole('button', { name: current }));
  // jsdom has no popovers, so the open menu counts as hidden there.
  await user.click(await screen.findByRole('menuitemradio', { name, hidden: true }));
}

test('the choice beside the page keeps the address and is saved for the person', async () => {
  const api = server('en');
  const app = await openApp('/menu?from=here', api);
  await heading('Menu');
  const addresses = () => screen.getAllByRole('link').map((link) => link.getAttribute('href'));
  const before = addresses();

  await choose(app.user, 'Language: English', 'Deutsch');

  await screen.findByRole('button', { name: 'Sprache: Deutsch' });
  await waitFor(() => expect(api.sent(KEEP)).toEqual([{ locale: 'de' }]));
  await waitFor(() => expect(window.sessionStorage.getItem(STORE)).toBeNull());
  expect(app.address()).toBe('/menu?from=here');
  expect(addresses()).toEqual(before);
  expect(document.documentElement.lang).toBe('de');
});

test('a choice before the sign-in becomes the saved choice of the person', async () => {
  window.sessionStorage.setItem(STORE, 'de');
  const api = server('tr');
  await openApp('/', api);

  await screen.findByRole('button', { name: 'Sprache: Deutsch' });
  await waitFor(() => expect(api.sent(KEEP)).toEqual([{ locale: 'de' }]));
});

test('what the device remembers from somebody else does not count after the sign-in', async () => {
  window.localStorage.setItem(STORE, 'fr');
  const api = server('tr');
  await openApp('/', api, 'fr');

  await heading('Genel bakış');
  expect(api.sent(KEEP)).toEqual([]);
});

test('without a choice the browser comes before the organization', async () => {
  const browser = vi.spyOn(navigator, 'languages', 'get').mockReturnValue(['ja', 'es-MX']);
  await openApp('/', new FakeApi({ 'GET /me': speaking(null, 'de') }));

  await screen.findByRole('button', { name: 'Idioma: Español' });
  browser.mockRestore();
});

test('a choice that cannot be saved stays open in this tab, and the person learns why', async () => {
  const api = server('en', { [KEEP]: problem(403, 'auth.reauthentication_required') });
  const app = await openApp('/', api);

  await choose(app.user, 'Language: English', 'Türkçe');

  await heading('Genel bakış');
  await expectAlert('yeniden');
  expect(window.sessionStorage.getItem(STORE)).toBe('tr');
});

test('two choices in a row are saved in their order', async () => {
  let release = () => undefined as void;
  const held = new Promise<void>((resolve) => { release = resolve; });
  const api = server('en');
  const answer = (body: unknown) => ({ displayName: 'Ada', email: null, timeZone: null, ...(body as object), version: 2 });
  api.on({ [KEEP]: async (body) => { await held; return answer(body); } });
  const app = await openApp('/', api);

  await choose(app.user, 'Language: English', 'Deutsch');
  await choose(app.user, 'Sprache: Deutsch', 'English');
  release();

  await waitFor(() => expect(api.sent(KEEP)).toEqual([{ locale: 'de' }, { locale: 'en' }]));
  await waitFor(() => expect(window.sessionStorage.getItem(STORE)).toBeNull());
  expect(screen.getByRole('button', { name: 'Language: English' })).toBeInTheDocument();
});

test('a form before the sign-in keeps its values and the address keeps the way back', async () => {
  const app = await openApp('/sign-in?next=%2Fprofile', new FakeApi());
  const email = await screen.findByRole('textbox', { name: /Email/ });
  await app.user.type(email, 'ada@north.test');
  await app.user.click(screen.getByRole('combobox', { name: 'Language' }));
  await app.user.click(await screen.findByRole('option', { name: 'Türkçe', hidden: true }));

  await heading('Giriş yap');
  expect(email).toBeInTheDocument();
  expect(email).toHaveValue('ada@north.test');
  expect(app.address()).toBe('/sign-in?next=%2Fprofile');
});

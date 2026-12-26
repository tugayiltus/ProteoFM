// @vitest-environment jsdom
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { render, screen, waitFor } from '@testing-library/react';
import { createMemoryRouter, matchPath, type RouteObject } from 'react-router';
import { RouterProvider } from 'react-router/dom';
import { expect, test } from 'vitest';
import { FakeApi, problem } from '../test/fakeApi';
import { CODE } from '../test/invitations';
import { openApp } from '../test/openApp';
import { account } from '../test/people';
import { codeOfLink } from './features/invitations/invitationLink';
import { currentPath, movedPages, movedTrialPages, plannedPages } from './oldAddresses';
import { routePaths, trialPaths } from './routeManifest';
import { routes } from './routes';

const REPOSITORY = join(import.meta.dirname, '../..');
const SEGMENT = /^(?::[a-z][A-Za-z0-9]*|[a-z0-9]+(?:-[a-z0-9]+)*)$/;
const moves = [...movedPages, ...movedTrialPages];
const known: readonly string[] = [...routePaths, ...trialPaths];
const old = new Set(moves.map(({ from }) => from));

const read = (path: string) => readFileSync(join(REPOSITORY, path), 'utf8');
const filesIn = (folder: string, name: RegExp) => readdirSync(join(REPOSITORY, folder), { recursive: true, encoding: 'utf8' })
  .filter((file) => name.test(file)).map((file) => join(folder, file));
const flat = (list: RouteObject[]): RouteObject[] => list.flatMap((route) => [route, ...flat(route.children ?? [])]);
const sorted = (paths: readonly string[]) => [...paths].sort();
const hasGoodName = (path: string) =>
  path === '/' || (path.startsWith('/') && path.slice(1).split('/').every((part) => SEGMENT.test(part)));

/** The path of a link in the code, with a sample in the place of each value. */
const pathOfLink = (link: string) => link.replace(/\$?\{[^}]*\}/g, 'x').replace(/[?#].*/, '');
const leadsNowhere = (link: string) => !known.some((path) => matchPath(path, pathOfLink(link)));

/** Where the app stands after it opened an address, and what the way back leads to. */
async function follow(address: string) {
  const redirects = flat(routes).filter(({ path = '' }) => old.has(path));
  const router = createMemoryRouter(
    [...redirects, { path: '*', element: null }],
    { initialEntries: ['/profile', address], initialIndex: 1 },
  );
  const view = render(<RouterProvider router={router} />);
  await waitFor(() => expect(router.state.matches.map(({ route }) => route.path)).toEqual(['*']));
  const { pathname, search, hash } = router.state.location;
  await router.navigate(-1);
  const before = router.state.location.pathname;
  view.unmount();
  return { address: pathname + search + hash, before };
}

test('the manifest names every route and no other', () => {
  const paths = flat(routes).flatMap(({ path }) => (path === undefined || path === '*' || old.has(path) ? [] : [path]));
  expect(sorted(paths)).toEqual(sorted(known));
});

test('every route is described among the screens, and every described screen has a route', () => {
  const headings = read('docs/reference/screens.md').split('\n').filter((line) => line.startsWith('## '));
  const described = headings.flatMap((line) => [...line.matchAll(/`(\/[^`]*)`/g)].map(([, path = '']) => path));
  expect(sorted(described)).toEqual(sorted(known));
});

test('addresses are lowercase ASCII words with hyphens', () => {
  expect(known.filter((path) => !hasGoodName(path))).toEqual([]);
  expect(['/workOrders', '/work_orders', '/caf\u00e9', '/assets/', '/assets/:Id'].filter(hasGoodName)).toEqual([]);
});

test('every link that the server makes leads to a page', () => {
  const inModules = filesIn('src/ProteoFM.Modules', /\.cs$/)
    .flatMap((file) => [...read(file).matchAll(/"(\/[a-z][^"]*)"/g)].map(([, link = '']) => link))
    // The parts of a spreadsheet file have addresses of their own.
    .filter((link) => !link.startsWith('/xl/'));
  const inApi = filesIn('src/ProteoFM.Api', /\.cs$/)
    .flatMap((file) => [...read(file).matchAll(/Page = "([^"]*)"/g)].map(([, link = '']) => link));
  const links = [...inModules, ...inApi];
  expect(links).toEqual(expect.arrayContaining([
    '/invitations/accept', '/invitations/phone', '/join', '/join/request', '/reset-password', '/verify-email', '/q/{code}', '/work-orders/{id}',
    '/portal/requests/{id}', '/sign-in', '/profile/security',
  ]));
  expect(links.filter(leadsNowhere)).toEqual([]);
});

test('every link in the client leads to a page', () => {
  const links = filesIn('web/src', /\.tsx?$/)
    .filter((file) => !/\.test\.tsx?$|\.d\.ts$|(?:oldAddresses|routeManifest|routes)\.tsx?$/.test(file))
    .flatMap((file) => [...read(file).matchAll(/(["'`])(\/[a-z][^"'`\s]*)\1/g)].map(([, , link = '']) => link))
    .filter((link) => !link.startsWith('/api/'));
  expect(links).toEqual(expect.arrayContaining(['/admin/members', '/assets/${id}/label', '/field/my-jobs']));
  expect(links.filter(leadsNowhere)).toEqual([]);
});

test.each(moves)('$from leads to $to with its values, its query and what stands behind the #', async ({ from, to }) => {
  const rest = '?search=a%26b&page=2#code=x%2Fy';
  const fill = (path: string) => path.replace(':id', '0199a%20b') + rest;
  expect(await follow(fill(from))).toEqual({ address: fill(to), before: '/profile' });
});

test('an old address leads only to pages of the app', async () => {
  expect(moves.filter(({ to }) => !known.includes(to))).toEqual([]);
  expect((await follow('/varliklar/%2F%2Fevil.test')).address).toBe('/assets/%2F%2Fevil.test');
});

test('no old address hides a page or stands in the table twice', () => {
  const from = [...moves, ...plannedPages].map((move) => move.from);
  expect(from.filter((path) => known.includes(path))).toEqual([]);
  expect(from.filter((path, index) => from.indexOf(path) !== index)).toEqual([]);
});

test('a planned page gets its redirect as soon as it exists', () => {
  // A line that fails here moves from `plannedPages` to `movedPages`.
  expect(plannedPages.filter(({ to }) => known.includes(to))).toEqual([]);
});

test('an old address without a page shows the page for an unknown address', async () => {
  const app = await openApp('/satinalma/karsilastir', new FakeApi({ 'GET /me': account() }));
  await screen.findByRole('heading', { level: 1, name: 'Page not found' });
  expect(app.address()).toBe('/satinalma/karsilastir');
});

test('an old bookmark survives the sign-in with its new address', async () => {
  const app = await openApp('/is-emirleri/7?tab=files', new FakeApi({ 'GET /me': problem(401, 'auth.required') }));
  await screen.findByRole('heading', { level: 1, name: 'Sign in' });
  expect(app.address()).toBe('/sign-in?next=%2Fwork-orders%2F7%3Ftab%3Dfiles');
});

test('an old invitation works as a link and as pasted text, and its code stays behind the #', async () => {
  const app = await openApp(`/davet/kabul#code=${CODE}`, new FakeApi({ 'GET /me': problem(401, 'auth.required') }));
  await waitFor(() => expect(app.address()).toBe('/invitations/accept'));
  expect(app.router.state.location.hash).toBe(`#code=${CODE}`);
  expect(codeOfLink(`https://facility.test/davet/kabul#code=${CODE}`)).toBe(CODE);
  expect(currentPath('/anything')).toBe('/anything');
});

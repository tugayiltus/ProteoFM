import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { account, memberOfTwo } from '../test/people';
import { AVAILABLE, forAdministrator } from '../test/trial';
import type { Permission } from './api/session';
import en from './i18n/locales/en.json';
import { movedPages, movedTrialPages, plannedPages } from './oldAddresses';
import { routePaths, trialPaths } from './routeManifest';
import { navigationFor } from './shell/navigation';

const REPOSITORY = join(import.meta.dirname, '../..');
const read = (path: string): unknown => JSON.parse(readFileSync(join(REPOSITORY, path), 'utf8'));

/** The words of each area that the product leaves out (ADR-0082). The tests of the server read the same file. */
const areas = Object.entries(read('tests/out-of-scope.json') as Record<string, string[]>);

/** The names that say such a word, whole words only. The plural with an "s" counts as the same word. */
const outOfScope = (names: readonly string[]) => [...new Set(names)].flatMap((name) => {
  const words = ` ${(name.match(/[A-Z]+(?![a-z])|[A-Z]?[a-z]+/g) ?? []).join(' ').toLowerCase()} `;
  return areas.filter(([, terms]) => terms.some((term) => words.includes(` ${term} `) || words.includes(` ${term}s `)))
    .map(([area]) => `${name}: ${area}`);
});

/** The menu of somebody with every permission that the contract knows, also one that is added later. */
function wholeMenu() {
  const contract = read('web/src/api/openapi.json') as { components: { schemas: { Permission: { enum: Permission[] } } } };
  const permissions = contract.components.schemas.Permission.enum.map((permission) => ({ permission, facilityIds: null }));
  return navigationFor(memberOfTwo({ permissions }), forAdministrator(AVAILABLE)).flatMap(({ items }) => items);
}

test('a name of an area that is left out is found, and a similar name of the product is not', () => {
  expect(outOfScope(['/shops/:id', '/payrollRuns', 'Sales opportunities', '/meters/:id/tariffs'])).toEqual([
    '/shops/:id: shopping centre management', '/payrollRuns: personnel management', 'Sales opportunities: field sales',
    '/meters/:id/tariffs: billing of consumption',
  ]);
  expect(outOfScope(['/warehouses', 'Stores', '/workforce', '/field-service', '/meters', 'smallParts'])).toEqual([]);
});

test('no page and no planned page belongs to an area that is left out', () => {
  const addresses = [...routePaths, ...trialPaths, ...[...movedPages, ...movedTrialPages, ...plannedPages].map(({ to }) => to)];
  expect(outOfScope(addresses)).toEqual([]);
});

test('the menu with every permission has no entry of such an area, and each entry has a page', () => {
  const entries = wholeMenu();
  // The search sees more than the entries that everybody has.
  expect(entries.length).toBeGreaterThan(navigationFor(account()).flatMap(({ items }) => items).length);
  expect(entries.map(({ href }) => href)).toEqual(expect.arrayContaining(['/admin/members', '/costs', '/trial', '/workforce']));
  expect(outOfScope(entries.flatMap(({ href, text }) => [href, text, en.nav[text]]))).toEqual([]);
  expect(entries.map(({ href }) => href).filter((href) => !(routePaths as readonly string[]).includes(href))).toEqual([]);
});

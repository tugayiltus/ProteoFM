// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onParts, STOCK, WINDOW_NEED } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { onPurchases, REQUESTS } from '../../../test/purchasing';
import { chooseEntry, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const NEEDS = `GET ${STOCK}/window-needs`;
const PAGE = '/stock/window-needs';
const WINDOW = `${PAGE}?site=${SITE.id}&from=2027-01-04&to=2027-01-10`;

/** The page takes the clock of the site from the tree, and the works are links for whoever may open them. */
const VIEWER = ['ViewLocations', 'ViewWorkOrders', 'ViewStock'] as const;

const store = (more: Record<string, Handler | Reply> = {}, permissions: readonly Permission[] = [...VIEWER, 'RequestPurchases']) => (
  onPurchases(onParts(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  }))).on({ [NEEDS]: () => [WINDOW_NEED], ...more })
);

test('two works need more than there is, and neither an open nor a late delivery makes it less', async () => {
  const server = store();
  await openApp(WINDOW, server);
  const row = await rowOf(WINDOW_NEED.sku);
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual([
    'Part', 'Work orders', 'Needed', 'Reserved', 'Used', 'Available', 'On order', 'Expected delivery', 'Overdue', 'Missing',
  ]);
  const cells = row.getAllByRole('cell').map(({ textContent }) => textContent);
  expect(cells.slice(2, 6)).toEqual(['10 pcs', '0 pcs', '0 pcs', '7 pcs']);
  expect(cells[6]).toBe('Main store: 5 pcs');
  expect(cells[7]).toMatch(/^Main store: .*2027/);
  expect(cells[8]).toBe('Main store: 2 pcs late. Do not count on it.');
  expect(cells[9]).toContain('3 pcs');
  for (const { id, number } of WINDOW_NEED.works) {
    expect(row.getByRole('link', { name: number })).toHaveAttribute('href', `/work-orders/${id}`);
  }

  // The last day belongs to the window, so it ends when the next day starts at the site.
  const asked = new URLSearchParams(server.asked(NEEDS)[0]);
  expect(asked.get('facilityId')).toBe(SITE.id);
  expect(Date.parse(asked.get('until') ?? '') - Date.parse(asked.get('from') ?? '')).toBe(7 * 24 * 60 * 60 * 1000);
});

test('a missing part leads to a request that is filled in, and nothing is sent by itself', async () => {
  const server = store();
  const { user } = await openApp(WINDOW, server);
  await user.click((await rowOf(WINDOW_NEED.sku)).getByRole('link', { name: 'Ask for SEAL-25' }));
  expect(await screen.findByRole('dialog')).toBeVisible();
  await waitFor(() => expect(screen.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('3'));
  expect(server.sent(`POST ${REQUESTS}`)).toEqual([]);
});

test('whoever may not ask for a purchase sees what is missing without a link', async () => {
  await openApp(WINDOW, store({}, VIEWER));
  const row = await rowOf(WINDOW_NEED.sku);
  expect(row.getByText('3 pcs')).toBeVisible();
  expect(row.queryByRole('link', { name: 'Ask for SEAL-25' })).toBeNull();
});

test('the page asks for a site before it asks the server', async () => {
  const server = store();
  await openApp(PAGE, server);
  expect(await screen.findByRole('heading', { name: 'Choose a site to see what its work needs.' })).toBeVisible();
  expect(server.asked(NEEDS)).toEqual([]);
});

test('an asset chosen as a filter keeps the focus and goes to the server', async () => {
  const server = store({ [`GET /orgs/${NORTH.id}/assets`]: () => ({ items: [itemOf(BOOSTER)], total: 1 }) }, [...VIEWER, 'ViewAssets']);
  const { user } = await openApp(WINDOW, server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await waitFor(() => expect(new URLSearchParams(server.asked(NEEDS).at(-1)).get('assetId')).toBe(BOOSTER.id));
});

test('a window that is too long is explained at its last day', async () => {
  await openApp(`${PAGE}?site=${SITE.id}&from=2027-01-01&to=2027-12-31`, store({
    [NEEDS]: problem(400, 'validation.failed', { errors: { until: ['not_supported'] } }),
  }));
  expect((await screen.findAllByText('Choose at most three months.')).length).toBeGreaterThan(0);
  expect(screen.queryByRole('table')).toBeNull();
});

test('days without a need say so', async () => {
  await openApp(WINDOW, store({ [NEEDS]: () => [] }));
  expect(await screen.findByRole('heading', { name: 'No open work of these days needs parts.' })).toBeVisible();
});

test('places that cannot be read are an error and not a list that loads for ever', async () => {
  const server = store({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => problem(403, 'auth.forbidden') });
  await openApp(WINDOW, server);
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('status', { name: 'Loading' })).toBeNull();
  expect(server.asked(NEEDS)).toEqual([]);
});

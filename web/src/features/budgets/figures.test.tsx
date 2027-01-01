// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { COMMITMENTS, FIGURES, onAnnualBudgets, PARTLY_HIDDEN, YEAR, YEAR_PLAN } from '../../../test/annualBudgets';
import { onCosts, READING_COSTS } from '../../../test/costs';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';

const ADDRESS = `/budgets/annual/${YEAR_PLAN.id}`;
const plan = (more: Record<string, Handler | Reply> = {}) => onAnnualBudgets(onCosts(new FakeApi({
  'GET /me': account({ permissions: READING_COSTS }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);

/** The texts of one row, without the kinds of spaces that a currency brings. */
const cellsOf = (row: HTMLElement) => within(row).getAllByRole('cell').map((cell) => cell.textContent.replace(/\s/g, ' '));
const tableOf = async (name: string) => within(await screen.findByRole('table', { name }));
/** The value beside a name in the head of the page. */
const totalOf = (label: string) => {
  const [term] = screen.getAllByRole('term').filter((one) => one.textContent === label);
  return term?.nextElementSibling?.textContent.replace(/\s/g, ' ');
};

test('of 100,000 planned, 30,000 are spent and 20,000 ordered, so 50,000 are available', async () => {
  await openApp(ADDRESS, plan());
  expect(await screen.findByRole('heading', { level: 1, name: 'Annual plan 2027, TRY' })).toBeVisible();
  expect(await screen.findByText('Version 1, Approved.')).toBeVisible();
  expect(totalOf('Planned')).toBe('TRY 100,000.00');
  expect(totalOf('Spent')).toBe('TRY 30,000.00');
  expect(totalOf('Open commitment')).toBe('TRY 20,000.00');
  expect(totalOf('Available')).toBe('TRY 50,000.00');
  expect(totalOf('Forecast')).toBe('TRY 80,000.00');
});

test('the drawing and the table show the same numbers by month, kind and site', async () => {
  const app = await openApp(ADDRESS, plan());
  const months = await tableOf('By month');
  expect(cellsOf(months.getByRole('row', { name: /March/ }))).toEqual([
    'March', 'TRY 30,000.00', 'TRY 20,000.00', 'TRY 20,000.00', '-TRY 10,000.00More than planned', 'TRY 40,000.00',
  ]);
  const drawing = screen.getByRole('img', { name: /^By month/ });
  // What is spent and ordered stands in one bar, one after the other, so its end shows how far the plan is used.
  const barOf = (name: RegExp) => {
    const bar = within(drawing).getByText(name).closest('rect');
    return ['x', 'y', 'width'].map((attribute) => Number(bar?.getAttribute(attribute)));
  };
  const [spentAt = 0, spentRow, spentWidth = 0] = barOf(/^March, Spent: TRY\s20,000\.00$/);
  const [orderedAt, orderedRow] = barOf(/^March, Open commitment: TRY\s20,000\.00$/);
  expect(orderedAt).toBeCloseTo(spentAt + spentWidth);
  expect(orderedRow).toBe(spentRow);
  expect(within(drawing).queryByText(/^March, Available/)).toBeNull();
  expect(within(drawing).getByText(/^January, Planned: TRY\s40,000\.00$/)).toBeInTheDocument();
  // Each color has its name beside it.
  for (const name of ['Planned', 'Spent', 'Open commitment']) {
    expect(within(drawing).getByText(name)).toBeVisible();
  }

  await app.user.click(screen.getByRole('radio', { name: 'Kind of cost' }));
  expect(cellsOf((await tableOf('By kind of cost')).getByRole('row', { name: /Parts/ }))).toEqual([
    'Parts', 'TRY 60,000.00', 'TRY 20,000.00', 'TRY 20,000.00', 'TRY 20,000.00', 'TRY 70,000.00',
  ]);
  expect(app.address()).toBe(`${ADDRESS}?by=kind`);

  await app.user.click(screen.getByRole('radio', { name: 'Site' }));
  expect((await tableOf('By site')).getByRole('row', { name: new RegExp(OTHER_SITE.name) })).toBeVisible();
  expect(screen.getByRole('img', { name: /^By site/ })).toBeVisible();
});

test('what the person may not see is not shown with its reason, never as zero', async () => {
  await openApp(ADDRESS, plan({ [`GET ${YEAR}/figures`]: () => PARTLY_HIDDEN }));
  const table = await tableOf('By month');
  const labour = 'You may not see all labour.';
  const orders = 'You may not see all purchase orders.';
  expect(cellsOf(table.getByRole('row', { name: /January/ }))).toEqual([
    'January', 'TRY 40,000.00', `Not shown${labour}`, 'TRY 0.00', `Not shown${labour}`, `Not shown${labour}`,
  ]);
  expect(cellsOf(table.getByRole('row', { name: /March/ }))).toEqual([
    'March', 'TRY 30,000.00', 'TRY 20,000.00', `Not shown${orders}`, `Not shown${orders}`, `Not shown${orders}`,
  ]);
  // The sum of the year holds only the labour that the person sees.
  expect(totalOf('Spent')).toBe(`TRY 20,000.00Only a part of it${labour}`);
  expect(totalOf('Available')).toBe(`Not shown${labour}${orders}`);
  const drawing = within(screen.getByRole('img', { name: /^By month/ }));
  expect(drawing.queryByText(/^January, Spent/)).toBeNull();
  expect(drawing.queryByText(/^March, Open commitment/)).toBeNull();
});

test('other currencies stand apart and are never added', async () => {
  await openApp(ADDRESS, plan());
  expect(cellsOf((await tableOf('Other currencies')).getByRole('row', { name: /EUR/ }))).toEqual(['EUR', '€700.00', '€250.00']);
  expect(screen.getByText(/They are not part of the numbers above\.$/)).toBeVisible();
  expect(totalOf('Spent')).toBe('TRY 30,000.00');
});

test('a plan without other currencies does not speak of them', async () => {
  await openApp(ADDRESS, plan({ [`GET ${YEAR}/figures`]: () => ({ ...FIGURES, otherCurrencies: [] }) }));
  await tableOf('By month');
  expect(screen.queryByRole('heading', { name: 'Other currencies' })).toBeNull();
});

test('each open commitment leads to its order, page by page and by month', async () => {
  const route = `GET ${YEAR}/commitments`;
  const server = plan({ [route]: () => ({ items: COMMITMENTS, total: 60, isWithoutOrders: true }) });
  const app = await openApp(`${ADDRESS}?site=${SITE.id}`, server);
  await app.user.click(await screen.findByRole('tab', { name: 'Open commitments' }));
  const table = await tableOf('Open commitments');
  const [first, second] = table.getAllByRole('link', { name: 'PO-000007' });
  expect(first).toHaveAttribute('href', `/purchasing/orders/${COMMITMENTS[0]?.orderId}`);
  expect(second).toBeVisible();
  expect(table.getByText('Not delivered yet')).toBeVisible();
  expect(table.getByText('In the store, not used yet')).toBeVisible();
  expect(screen.getByText(/^Some orders are not in this list/)).toBeVisible();

  const month = screen.getByRole('combobox', { name: 'Month' });
  await app.user.click(month);
  await app.user.click(await listOf(month).findByRole('option', { name: 'March', hidden: true }));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(route).at(-1)))).toMatchObject({ month: '3', facilityId: SITE.id, page: '1' }));
  await app.user.click(screen.getByRole('button', { name: /next/i }));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(route).at(-1)))).toMatchObject({ month: '3', page: '2' }));
});

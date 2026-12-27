// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { COST_SUMMARY, COSTS, CRANE, FILTER, LABOUR, onCosts, READING_COSTS, SUMMARY_WITHOUT_LABOUR } from '../../../test/costs';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { JOB, sideRoutes } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const none = () => ({ items: [], total: 0 });

const work = (more: Record<string, Handler | Reply> = {}, permissions = READING_COSTS) => onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET ${ONE}`]: () => JOB,
  [`GET ${ONE}/history`]: none,
  [`GET ${ONE}/time-entries`]: none,
  [`GET ${ONE}/files`]: none,
  ...sideRoutes(ONE),
})).on({ [`GET ${COSTS}`]: () => ({ items: [LABOUR, FILTER, CRANE], total: 3, isWithoutLabour: false }), ...more });

test('a work order shows time, parts and extra costs as lines of their own', async () => {
  await openApp(`/work-orders/${JOB.id}`, work());
  const lines = within(await screen.findByRole('table', { name: 'Costs' }));
  expect(lines.getByText('120 min at TRY 300.00 an hour')).toBeVisible();
  expect(lines.getByText('1 at TRY 500.00 per unit')).toBeVisible();
  expect(lines.getByText('Crane for one day')).toBeVisible();
  expect(screen.getByRole('link', { name: 'Every cost of this work' })).toHaveAttribute('href', `/costs?work=${JOB.id}`);
});

test('labour that the reader may not see is named as left out', async () => {
  await openApp(`/work-orders/${JOB.id}`, work({
    [`GET ${COSTS}`]: () => ({ items: [FILTER], total: 1, isWithoutLabour: true }),
    [`GET ${COST_SUMMARY}`]: () => SUMMARY_WITHOUT_LABOUR,
  }));
  const lines = within(await screen.findByRole('table', { name: 'Costs' }));
  expect(await screen.findByText('Labour is left out')).toBeVisible();
  expect(lines.queryByText(/an hour/)).toBeNull();
});

test('without the right to costs the work order asks for none and shows none', async () => {
  const server = work({}, READING_COSTS.filter(({ permission }) => permission !== 'ViewStockCosts'));
  await openApp(`/work-orders/${JOB.id}`, server);
  await screen.findByRole('heading', { name: 'Comments' });
  expect(screen.queryByRole('heading', { name: 'Costs' })).toBeNull();
  expect(server.calls.some(({ route }) => route.startsWith(`GET ${COSTS}`))).toBe(false);
});

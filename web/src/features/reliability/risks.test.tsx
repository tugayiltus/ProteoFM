// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { NOISY, riskAnswers, RISKS, TREND, WARM } from '../../../test/risks';
import { PUMP_CHECK } from '../../../test/workOrders';
import type { Permission } from '../../api/session';

const LIST = `GET ${RISKS}`;
const READER: Permission[] = ['ViewAssets', 'ViewLocations'];
const PLANNER: Permission[] = [...READER, 'ViewWorkOrders', 'ManageWorkOrders'];

function risks(more: Record<string, Handler | Reply> = {}, permissions = PLANNER) {
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    ...riskAnswers(),
    ...more,
  });
}

type User = Awaited<ReturnType<typeof openApp>>['user'];

async function choose(user: User, name: RegExp, option: string) {
  const selector = screen.getByRole('combobox', { name });
  await user.click(selector);
  // jsdom knows no popover, so the open list still counts as hidden.
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

test('the board names the risk, its reason, the confidence in words, the horizon and the proposed action', async () => {
  await openApp('/reliability', risks());

  expect(await screen.findByRole('heading', { level: 1, name: 'Risks of assets' })).toBeVisible();
  const table = within(await screen.findByRole('table', { name: 'Assets at risk' }));
  const [, warm, trend, noisy] = table.getAllByRole('row');
  expect(warm).toHaveTextContent('Unusual sensor values');
  expect(warm).toHaveTextContent('Medium');
  expect(warm).toHaveTextContent('Next 7 days');
  expect(warm).toHaveTextContent('Inspect the asset');
  expect(warm).toHaveTextContent('Open');
  expect(trend).toHaveTextContent('The comparison rests on little data.');
  expect(trend).toHaveTextContent('Review the maintenance plan');
  expect(noisy).toHaveTextContent('High');
});

test('the timeline shows only unusual values and says which of them are still open', async () => {
  await openApp('/reliability', risks());

  expect(await screen.findByRole('img', { name: /^Booster pump: since .+ still open at the last check/ })).toBeVisible();
  expect(screen.getAllByRole('img', { name: /: since | to / })).toHaveLength(2);
});

test('no page of a risk writes a probability', async () => {
  const { user } = await openApp('/reliability', risks());
  await screen.findByRole('table', { name: 'Assets at risk' });
  expect(document.body).not.toHaveTextContent('%');

  await user.click((await rowOf(WARM.asset.name)).getByRole('link'));
  await screen.findByRole('table', { name: 'Reasons' });
  expect(document.body).not.toHaveTextContent('%');
});

test('the filters stand in the address and in the question to the server', async () => {
  const api = risks();
  const { user } = await openApp(`/reliability?asset=${BOOSTER.id}`, api);
  await screen.findByRole('table', { name: 'Assets at risk' });
  await choose(user, /^Confidence/, 'Insufficient');
  await choose(user, /^State/, 'Open');

  await waitFor(() => expect(api.asked(LIST).at(-1)).toContain('isOpen=true'));
  expect(api.asked(LIST).at(-1)).toContain('confidence=Insufficient');
  expect(api.asked(LIST).at(-1)).toContain(`assetId=${BOOSTER.id}`);
  await user.click(screen.getByRole('button', { name: 'Show all assets' }));
  await waitFor(() => expect(api.asked(LIST).at(-1)).not.toContain('assetId'));
});

test('a risk shows its method, the observations beside the usual value and its gap as unknown', async () => {
  await openApp(`/reliability/risks/${WARM.id}`, risks());

  expect(await screen.findByRole('heading', { level: 1, name: 'Unusual sensor values: Booster pump' })).toBeVisible();
  expect(screen.getByText('Comparison with the asset’s own past, version 1')).toBeVisible();
  const mean = await rowOf('Mean of the sensor');
  expect(mean.getByText('71.5 degC')).toBeVisible();
  expect(mean.getByText('48 degC')).toBeVisible();
  expect((await rowOf('Time without values')).getByText('Unknown, not normal')).toBeVisible();
  expect(screen.getByRole('img', { name: 'Sensor 1: 5 hr of 24 hr without values, unknown' })).toBeVisible();
});

test('a trend leads to the downtimes and the repairs that it counted', async () => {
  await openApp(`/reliability/risks/${TREND.id}`, risks());

  expect(await screen.findByRole('link', { name: 'Counted downtimes' })).toHaveAttribute('href', `/assets/${BOOSTER.id}/downtime`);
  expect(screen.getByRole('link', { name: 'Counted repair 1' })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(screen.queryByText('Unknown, not normal')).not.toBeInTheDocument();
});

test('only a person who may order work gets the way to it', async () => {
  await openApp(`/reliability/risks/${WARM.id}`, risks());
  expect(await screen.findByRole('link', { name: 'New work order' })).toHaveAttribute('href', `/work-orders/new?asset=${BOOSTER.id}`);
});

test('a reader sees the proposed action without a button', async () => {
  await openApp(`/reliability/risks/${WARM.id}`, risks({}, READER));

  expect(await screen.findByText('Inspect the asset')).toBeVisible();
  expect(screen.queryByRole('link', { name: 'New work order' })).not.toBeInTheDocument();
});

test.each([
  ['/reliability', 'There is nothing here yet.'],
  ['/reliability?state=ended', 'No risk matches.'],
])('the empty list at %s says whether a filter is the reason', async (path, text) => {
  await openApp(path, risks({ [LIST]: () => ({ items: [], total: 0 }) }));

  expect(await screen.findByText(text)).toBeVisible();
});

test('a risk that is gone says so', async () => {
  await openApp(`/reliability/risks/${NOISY.id}`, risks({ [`GET ${RISKS}/${NOISY.id}`]: () => problem(404, 'not_found') }));

  await expectAlert('This item does not exist any more.');
});

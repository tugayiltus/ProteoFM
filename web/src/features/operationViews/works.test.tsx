// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { COUNTED_WORKS, onOperationViews, OPERATION_ROUTE } from '../../../test/operationViews';
import { account } from '../../../test/people';
import { PUMP_CHECK } from '../../../test/workOrders';

const WORKS = `GET ${OPERATION_ROUTE}/OP01/work-orders`;
const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
}));
const asked = (api: FakeApi, route = WORKS) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));

test('a count of a row opens as many works, with the filter of the view, and the way back restores it', async () => {
  const api = server();
  const { address, user } = await openApp('/reports/operations/OP01?from=2027-01-04&fromTime=08:00&status=Closed', api);
  const table = await screen.findByRole('table', { name: 'Productivity' });
  await user.click(within(table).getByRole('link', { name: 'Completed: 4' }));
  expect(await screen.findByText('4 works')).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1, name: 'Productivity: Completed' })).toBeInTheDocument();
  expect(screen.getByText('The works behind this count of one row.')).toBeInTheDocument();
  expect(asked(api)).toEqual({
    from: '2027-01-04', fromTime: '08:00', status: 'Closed', figure: 'Completed', row: 'main-inspection', page: '1', pageSize: '25',
  });
  await user.click(screen.getByRole('link', { name: 'Back to the report' }));
  expect(await screen.findByRole('table', { name: 'Productivity' })).toBeInTheDocument();
  expect(address()).toBe('/reports/operations/OP01?from=2027-01-04&fromTime=08%3A00&status=Closed');
});

test('a total opens the works of the whole selection, and zero opens nothing', async () => {
  const api = server();
  const { user } = await openApp('/reports/operations/OP01', api);
  const table = await screen.findByRole('table', { name: 'Productivity' });
  expect(within(table).getByText('0')).toBeInTheDocument();
  expect(within(table).queryByRole('link', { name: 'Without time: 0' })).not.toBeInTheDocument();
  await user.click(screen.getByRole('link', { name: 'Completed: 9' }));
  expect(await screen.findByText('9 works')).toBeInTheDocument();
  expect(screen.getByText('The works behind this total.')).toBeInTheDocument();
  expect(asked(api)).toEqual({ figure: 'Completed', page: '1', pageSize: '25' });
});

test('each work leads to itself, and what is left out about a person is named', async () => {
  await openApp('/reports/operations/OP01/works?figure=Completed', server());
  const table = await screen.findByRole('table', { name: 'Productivity: Completed' });
  expect(within(table).getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  const [, open, hidden] = within(table).getAllByRole('row');
  expect(open).toHaveTextContent(/Can Demir.*Dec 24, 2026, 12:00\sPM.*Nothing entered.*30 minutes/);
  expect(hidden).toHaveTextContent(/Person left out.*Time left out/);
});

test('the works come by page, and the page of the report stays in the way back', async () => {
  const api = server().on({ [WORKS]: () => ({ items: COUNTED_WORKS, total: 40 }) });
  const { address, user } = await openApp('/reports/operations/OP01/works?figure=Completed&viewPage=2', api);
  await user.click(await screen.findByRole('button', { name: /next/i }));
  await waitFor(() => expect(asked(api)).toEqual({ figure: 'Completed', page: '2', pageSize: '25' }));
  expect(address()).toContain('viewPage=2');
  expect(screen.getByRole('link', { name: 'Back to the report' })).toHaveAttribute('href', '/reports/operations/OP01?page=2');
});

test('a count that opens no list and a refused filter say so', async () => {
  const api = server().on({ [WORKS]: () => problem(400, 'report.range') });
  const { router } = await openApp('/reports/operations/OP01/works?figure=NetMinutes', api);
  expect(await screen.findByRole('heading', { name: 'There is no list of works for this count.' })).toBeInTheDocument();
  expect(api.asked(WORKS)).toEqual([]);
  await router.navigate('/reports/operations/OP01/works?figure=Completed&from=2020-01-01');
  await expectAlert('This period is too long for the report. Choose fewer days.');
});

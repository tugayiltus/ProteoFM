// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { MAINTENANCE_ANSWER, onOperationViews, OPERATION_ROUTE, PRODUCTIVITY_ANSWER } from '../../../test/operationViews';
import { account } from '../../../test/people';
import { OPERATIONS } from '../../../test/teams';
import { DRIP, PUMP_CHECK } from '../../../test/workOrders';

const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
}));
/** What the cells of a table say, row by row, with ordinary spaces. */
const cellsOf = (table: HTMLElement) => within(table).getAllByRole('row').slice(1)
  .map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent.replaceAll(/\s/g, ' ')));
const headersOf = (table: HTMLElement) => within(table).getAllByRole('columnheader').map(({ textContent }) => textContent);

test('four works in two hours are two an hour, and a row without time says why it has no rate', async () => {
  await openApp('/reports/operations/OP01', server());
  const table = await screen.findByRole('table', { name: 'Productivity' });
  expect(headersOf(table)).toEqual(['Site', 'Kind of work', 'Department', 'Team', 'Completed', 'Net labour', 'Works per hour', 'Without time']);
  const [withTime, withoutTime, elsewhere] = cellsOf(table);
  expect(withTime?.slice(4)).toEqual(['4', '120 minutes', '2', '0']);
  expect(withoutTime?.slice(4)).toEqual(['3', 'No time entered', 'No time entered', '3']);
  expect(elsewhere?.slice(2, 4)).toEqual(['Without a department', 'Without a team']);
});

test('the totals stand for the whole selection, and a column without a total has none', async () => {
  await openApp('/reports/operations/OP01', server());
  expect(await screen.findByRole('heading', { name: 'Totals' })).toBeInTheDocument();
  expect(screen.getByText('180 minutes')).toBeInTheDocument();
  expect(screen.queryByText('Nothing entered')).not.toBeInTheDocument();
});

test('amounts of two currencies stand beside each other and are not added', async () => {
  await openApp('/reports/operations/OP11', server());
  const table = await screen.findByRole('table', { name: 'All tasks' });
  const [pump, drip] = cellsOf(table);
  expect(pump).toEqual([
    PUMP_CHECK.number, PUMP_CHECK.title, SITE.name, 'Inspection', 'High', 'Closed', OPERATIONS.name, 'Night shift', 'Ada Yılmaz', 'Dec 24, 2026, 12:00 PM',
    'Dec 25, 2026, 12:30 AM', '120 minutes', 'TRY 250.00, €40.00', '1',
  ]);
  expect(drip?.slice(10, 13)).toEqual(['Nothing entered', 'No time entered', 'No cost']);
  expect(within(table).getByRole('link', { name: PUMP_CHECK.number })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(within(table).getByRole('link', { name: DRIP.number })).toHaveAttribute('href', `/work-orders/${DRIP.id}`);
  expect(screen.getByText(/^TRY\s250\.00, €40\.00 \(Without labour\)$/)).toBeInTheDocument();
  expect(screen.getByText('The times in the table are those of the site.')).toBeInTheDocument();
});

test('data about people that is left out is explained once above the table', async () => {
  await openApp('/reports/operations/OP05', server());
  const table = await screen.findByRole('table', { name: 'Waiting maintenance' });
  const explained = screen.getAllByText(/^Data about people is left out/);
  expect(explained).toHaveLength(1);
  expect(explained[0]?.compareDocumentPosition(table)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  expect(cellsOf(table)[0]?.slice(3, 9)).toEqual([
    'Late', 'Dec 30, 2026, 9:00 AM', 'Jan 2, 2027, 9:00 AM', OPERATIONS.name, 'Without a team', 'No permission',
  ]);
  expect(MAINTENANCE_ANSWER.hidesPersons).toBe(true);
});

test('rows come by page, and the totals stay', async () => {
  const route = `GET ${OPERATION_ROUTE}/OP01`;
  const api = server().on({ [route]: () => ({ ...PRODUCTIVITY_ANSWER, rows: { ...PRODUCTIVITY_ANSWER.rows, total: 40 } }) });
  const { address, user } = await openApp('/reports/operations/OP01', api);
  await user.click(await screen.findByRole('button', { name: /next/i }));
  await waitFor(() => expect(new URLSearchParams(api.asked(route).at(-1)).get('page')).toBe('2'));
  expect(address()).toContain('page=2');
  expect(screen.getByText('180 minutes')).toBeInTheDocument();
});

test('without work the page says so instead of showing an empty table', async () => {
  await openApp('/reports/operations/OP04', server());
  expect(await screen.findByRole('heading', { name: 'No work matches this selection.' })).toBeInTheDocument();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

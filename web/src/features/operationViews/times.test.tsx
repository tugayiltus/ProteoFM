// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { onOperationViews, OPERATION_ROUTE, VIEWS } from '../../../test/operationViews';
import { account } from '../../../test/people';

const ROUTE = `GET ${OPERATION_ROUTE}/OP03`;
const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
}));
const asked = (api: FakeApi) => Object.fromEntries(new URLSearchParams(api.asked(ROUTE).at(-1)));
const headersOf = (table: HTMLElement) => within(table).getAllByRole('columnheader').map(({ textContent }) => textContent);
/** What stands in one column, from the first row to the last. */
const columnOf = (table: HTMLElement, header: string) => within(table).getAllByRole('row').slice(1)
  .map((row) => within(row).getAllByRole('cell')[headersOf(table).indexOf(header)]?.textContent.replaceAll(/\s/g, ' '));

test('labour, elapsed time, waiting, plan and service level stand apart and are explained', async () => {
  await openApp('/reports/operations/OP03', server());
  const table = await screen.findByRole('table', { name: 'Performance' });
  expect(columnOf(table, 'Net labour')).toEqual(['40 minutes']);
  expect(columnOf(table, 'Elapsed time')).toEqual(['30 minutes']);
  expect(columnOf(table, 'Of it waiting')).toEqual(['10 minutes']);
  expect(columnOf(table, 'Planned time')).toEqual(['45 minutes']);
  expect(columnOf(table, 'Difference to the plan')).toEqual(['-5 minutes']);
  expect(columnOf(table, 'Service level time')).toEqual(['No target']);
  expect(screen.getByRole('heading', { name: 'How to read the times' })).toBeInTheDocument();
  expect(screen.getByText('Net labour adds up the time of every person. Two people for twenty minutes are forty minutes.')).toBeInTheDocument();
  expect(screen.getByText(/^Elapsed time is what the clock shows .* it is twenty minutes\.$/)).toBeInTheDocument();
  expect(screen.getByText('Waiting is the part of the elapsed time in which nobody worked.')).toBeInTheDocument();
});

test('the split by person is off at first and stands in the address', async () => {
  const api = server();
  const { address, user } = await openApp('/reports/operations/OP03', api);
  const table = await screen.findByRole('table', { name: 'Performance' });
  const split = screen.getByRole('switch', { name: /^Split by person/ });
  expect(split).not.toBeChecked();
  expect(headersOf(table)).not.toContain('Person');
  expect(asked(api)).toEqual({ page: '1', pageSize: '25' });
  await user.click(split);
  await waitFor(() => expect(headersOf(screen.getByRole('table', { name: 'Performance' }))).toContain('Person'));
  expect(asked(api)).toEqual({ byPerson: 'true', page: '1', pageSize: '25' });
  expect(address()).toContain('byPerson=true');
  const people = screen.getByRole('table', { name: 'Performance' });
  // The order of the server is the order of the names, and nothing on the page sorts by a figure.
  expect(columnOf(people, 'Person')).toEqual(['Can Demir', 'Deniz Kaya']);
  expect(columnOf(people, 'Difference to the plan')).toEqual(['Not comparable', 'Not comparable']);
  expect(within(people).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.getByText('The people stand in the order of their names. The numbers do not judge anybody.')).toBeInTheDocument();
});

test('who may not see persons is offered no split, also not through the address', async () => {
  const api = server().on({ [`GET ${OPERATION_ROUTE}`]: () => VIEWS.map((view) => ({ ...view, canSplitByPerson: false })) });
  await openApp('/reports/operations/OP03?byPerson=true', api);
  expect(await screen.findByRole('table', { name: 'Performance' })).toBeInTheDocument();
  expect(screen.queryByRole('switch', { name: /^Split by person/ })).not.toBeInTheDocument();
  expect(asked(api)).toEqual({ page: '1', pageSize: '25' });
});

test('a view without these times explains nothing about them', async () => {
  await openApp('/reports/operations/OP01', server());
  expect(await screen.findByRole('table', { name: 'Productivity' })).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'How to read the times' })).not.toBeInTheDocument();
});

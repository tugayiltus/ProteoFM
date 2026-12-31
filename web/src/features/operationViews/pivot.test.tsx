// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { onOperationViews, OPERATION_ROUTE, PRODUCTIVITY_ANSWER } from '../../../test/operationViews';
import { account } from '../../../test/people';
import { listOf } from '../../../test/queries';

const ROUTE = `GET ${OPERATION_ROUTE}/OP01`;
const server = () => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewReports', facilityIds: null }] }),
}));
const cellsOf = (table: HTMLElement) => within(table).getAllByRole('row').slice(1)
  .map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent.replaceAll(/\s/g, ' ')));
const NIGHT_GROUP = 'Main site · Operations · Night shift';
const WEST_GROUP = 'West site · Without a department · Without a team';

test('the drawing and the table show the same numbers from one answer', async () => {
  const api = server();
  await openApp('/reports/operations/OP01', api);
  const table = await screen.findByRole('table', { name: 'Completed by kind of work' });
  expect(within(table).getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Site · Department · Team', 'Inspection', 'Cleaning']);
  expect(cellsOf(table)).toEqual([[NIGHT_GROUP, '4', '3'], [WEST_GROUP, '2', 'No work']]);
  const drawing = screen.getByRole('img', { name: /^Completed by kind of work: a drawing of 3 values/ });
  expect([...drawing.querySelectorAll('title')].map(({ textContent }) => textContent)).toEqual([
    `${NIGHT_GROUP} · Inspection: 4`, `${NIGHT_GROUP} · Cleaning: 3`, `${WEST_GROUP} · Inspection: 2`,
  ]);
  expect(api.asked(ROUTE)).toHaveLength(1);
});

test('the rate of work without time is a reason in the drawing and in the table', async () => {
  const api = server();
  const { address, user } = await openApp('/reports/operations/OP01', api);
  const figure = await screen.findByRole('combobox', { name: /^Figure/ });
  await user.click(figure);
  await user.click(await listOf(figure).findByRole('option', { name: 'Works per hour', hidden: true }));
  const table = await screen.findByRole('table', { name: 'Works per hour by kind of work' });
  expect(cellsOf(table)[0]).toEqual([NIGHT_GROUP, '2', 'No time entered']);
  const drawing = screen.getByRole('img', { name: /^Works per hour by kind of work/ });
  expect(within(drawing).getByText(`${NIGHT_GROUP} · Cleaning: No time entered`)).toBeInTheDocument();
  expect(address()).toContain('measure=WorksPerHour');
  expect(api.asked(ROUTE)).toHaveLength(1);
});

test('two teams with the same name stay two groups', async () => {
  const [first] = PRODUCTIVITY_ANSWER.rows.items;
  const rows = { items: ['one', 'two'].flatMap((key) => (first ? [{ ...first, key }] : [])), total: 2 };
  await openApp('/reports/operations/OP01', server().on({ [ROUTE]: () => ({ ...PRODUCTIVITY_ANSWER, rows }) }));
  expect(cellsOf(await screen.findByRole('table', { name: 'Completed by kind of work' }))).toEqual([[NIGHT_GROUP, '4'], [NIGHT_GROUP, '4']]);
});

test('the comparison says that it holds only the rows of this page', async () => {
  const rows = { ...PRODUCTIVITY_ANSWER.rows, total: 40 };
  await openApp('/reports/operations/OP01', server().on({ [ROUTE]: () => ({ ...PRODUCTIVITY_ANSWER, rows }) }));
  expect(await screen.findByText('The comparison shows the rows of this page.')).toBeInTheDocument();
});

test('a view without a comparison shows none', async () => {
  await openApp('/reports/operations/OP11', server());
  await waitFor(() => expect(screen.getByRole('table', { name: 'All tasks' })).toBeInTheDocument());
  expect(screen.queryByRole('heading', { name: 'Compared by kind of work' })).not.toBeInTheDocument();
});

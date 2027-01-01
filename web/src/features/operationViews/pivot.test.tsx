// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { openApp } from '../../../test/openApp';
import { KINDS_ANSWER } from '../../../test/interventions';
import { operationServer, OPERATION_ROUTE, PRODUCTIVITY_ANSWER } from '../../../test/operationViews';
import { listOf } from '../../../test/queries';

const ROUTE = `GET ${OPERATION_ROUTE}/OP01`;
const cellsOf = (table: HTMLElement) => within(table).getAllByRole('row').slice(1)
  .map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent.replaceAll(/\s/g, ' ')));
const NIGHT_GROUP = 'Main site · Operations · Night shift';
const WEST_GROUP = 'West site · Without a department · Without a team';

test('the drawing and the table show the same numbers from one answer', async () => {
  const api = operationServer();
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
  const api = operationServer();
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
  await openApp('/reports/operations/OP01', operationServer().on({ [ROUTE]: () => ({ ...PRODUCTIVITY_ANSWER, rows }) }));
  expect(cellsOf(await screen.findByRole('table', { name: 'Completed by kind of work' }))).toEqual([[NIGHT_GROUP, '4'], [NIGHT_GROUP, '4']]);
});

test('the works of all floors and kinds of one building and one group of work are added up', async () => {
  const [inspection, other] = KINDS_ANSWER.rows.items;
  const items = inspection && other ? [inspection, { ...inspection, key: 'inspection-upstairs' }, other] : [];
  const api = operationServer().on({ [`GET ${OPERATION_ROUTE}/V02`]: () => ({ ...KINDS_ANSWER, rows: { items, total: items.length } }) });
  await openApp('/reports/operations/V02', api);
  const table = await screen.findByRole('table', { name: 'Works by kind of work' });
  expect(cellsOf(table)).toEqual([['Main site · Laboratory', '8', '2']]);
  const drawing = screen.getByRole('img', { name: /^Works by kind of work: a drawing of 2 values/ });
  expect([...drawing.querySelectorAll('title')].map(({ textContent }) => textContent)).toEqual([
    'Main site · Laboratory · Inspection: 8', 'Main site · Laboratory · Other work: 2',
  ]);
});

test('the comparison says that it holds only the rows of this page', async () => {
  const rows = { ...PRODUCTIVITY_ANSWER.rows, total: 40 };
  await openApp('/reports/operations/OP01', operationServer().on({ [ROUTE]: () => ({ ...PRODUCTIVITY_ANSWER, rows }) }));
  expect(await screen.findByText('The comparison shows the rows of this page.')).toBeInTheDocument();
  // The cleaning of the west site can stand on another page, so nobody may say that there is none.
  expect(cellsOf(screen.getByRole('table', { name: 'Completed by kind of work' }))[1]).toEqual([WEST_GROUP, '2', 'Not on this page']);
});

test('a view without a comparison shows none', async () => {
  await openApp('/reports/operations/OP11', operationServer());
  await waitFor(() => expect(screen.getByRole('table', { name: 'All tasks' })).toBeInTheDocument());
  expect(screen.queryByRole('heading', { name: 'Compared by kind of work' })).not.toBeInTheDocument();
});

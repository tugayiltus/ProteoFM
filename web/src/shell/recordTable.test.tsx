// @vitest-environment jsdom
import { proportional, type TableColumn } from '@astryxdesign/core/Table';
import { render, renderHook, screen } from '@testing-library/react';
import { expect, test } from 'vitest';
import { screenOf, screenWith } from '../../test/screens';
import { DetailColumns } from './DetailColumns';
import { FigureTable } from './FigureTable';
import { RecordTable } from './RecordTable';
import { useSharedWidth } from './useSharedWidth';

type Row = { id: string; name: string; state: string | null } & Record<string, unknown>;

const COLUMNS: TableColumn<Row>[] = [
  { key: 'name', header: 'Name' },
  { key: 'state', header: 'State' },
  { key: 'place', header: 'Place', renderCell: ({ id }) => `Place of ${id}` },
];
const ROWS: Row[] = [{ id: 'one', name: 'Pump', state: 'Open' }, { id: 'two', name: 'Fan', state: null }];

const show = () => render(<RecordTable<Row> aria-label="Records" idKey="id" data={ROWS} columns={COLUMNS} />);

test('a wide screen shows each column of a record', () => {
  show();
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Name', 'State', 'Place']);
});

test('a narrow screen shows everything of a record in one cell, each part with the name of its column', () => {
  screenWith('(max-width: 40rem)');
  show();
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Name']);
  expect(screen.getAllByRole('cell').map(({ textContent }) => textContent)).toEqual([
    'PumpStateOpenPlacePlace of one', 'FanState–PlacePlace of two',
  ]);
});

test('a folded record without an action does not show the name of the empty column', () => {
  screenWith('(max-width: 40rem)');
  const columns: TableColumn<Row>[] = [
    { key: 'name', header: 'Name' }, { key: 'actions', header: 'Actions', renderCell: ({ state }) => state !== null && 'Close' },
  ];
  render(<RecordTable<Row> aria-label="Records" idKey="id" data={ROWS} columns={columns} />);
  expect(screen.getAllByRole('cell').map(({ textContent }) => textContent)).toEqual(['PumpActionsClose', 'Fan']);
});

const showBesideFacts = () => render(
  <DetailColumns facts="Facts"><RecordTable<Row> aria-label="Records" idKey="id" data={ROWS} columns={COLUMNS} /></DetailColumns>,
);

test('beside the facts of a record the cells stand below each other when the columns do not fit', () => {
  screenWith('(min-width: 64rem)');
  showBesideFacts();
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Name']);
});

test('beside the facts of a record the columns stay when the screen has room for them, the facts and the menu', () => {
  // Three columns of 60, 320 for the facts and 312 for the menu and the space around.
  screenWith('(min-width: 64rem)', '(min-width: 812px)');
  showBesideFacts();
  expect(screen.getAllByRole('columnheader')).toHaveLength(COLUMNS.length);
});

/** With their own shares these columns need 800, because a quarter must hold 200. Their least widths together are 500. */
const SHARED: TableColumn<Row>[] = [
  { key: 'name', header: 'Name', width: proportional(2, { minWidth: 200 }) },
  { key: 'place', header: 'Place', width: proportional(1, { minWidth: 200 }) },
  { key: 'actions', header: 'Actions', width: proportional(1, { minWidth: 100 }) },
];
const leastWidths = () => renderHook(() => useSharedWidth(SHARED)).result.current.shared
  .map(({ width }) => (width?.type === 'proportional' ? width.minWidth : null));

test('columns with room keep their own shares', () => {
  screenWith('(min-width: 1060px)', '(min-width: 760px)');
  expect(renderHook(() => useSharedWidth(SHARED)).result.current.shared).toEqual(SHARED);
});

test('columns without room for their shares get the space by their least widths', () => {
  screenWith('(min-width: 760px)');
  expect(leastWidths()).toEqual([200, 200, 100]);
});

test('columns that are still too wide shrink, but not the column with the buttons', () => {
  screenWith();
  expect(leastWidths()).toEqual([140, 140, 100]);
});

test('a column with a state never shrinks, because its text takes no second line', () => {
  screenWith();
  const columns: TableColumn<Row>[] = [
    { key: 'name', header: 'Name', width: proportional(1, { minWidth: 200 }) },
    { key: 'state', header: 'State', width: proportional(1, { minWidth: 200 }) },
  ];
  const { shared } = renderHook(() => useSharedWidth(columns)).result.current;
  expect(shared.map(({ width }) => (width?.type === 'proportional' ? width.minWidth : null))).toEqual([140, 200]);
});

test('a column is at least as wide as the longest word of its header', () => {
  screenWith();
  const columns: TableColumn<Row>[] = [
    { key: 'name', header: 'Number of the manufacturer', width: proportional(1, { minWidth: 60 }) },
    { key: 'place', header: 'Place', width: proportional(1, { minWidth: 200 }) },
  ];
  const { shared } = renderHook(() => useSharedWidth(columns)).result.current;
  // Twelve letters of 8 and the edges of 24. The other column has room to shrink to seven tenths.
  expect(shared.map(({ width }) => (width?.type === 'proportional' ? width.minWidth : null))).toEqual([120, 140]);
});

/** At their smallest these columns take 350, 210 and 100. The menu takes 260 from 768 on. */
const LARGE: TableColumn<Row>[] = [
  { key: 'name', header: 'Name', width: proportional(1, { minWidth: 500 }) },
  { key: 'place', header: 'Place', width: proportional(1, { minWidth: 300 }) },
  { key: 'actions', header: 'Actions', width: proportional(1, { minWidth: 100 }) },
];

test.each([
  { pixels: 659, fits: false }, { pixels: 660, fits: true }, { pixels: 767, fits: true },
  { pixels: 768, fits: false }, { pixels: 919, fits: false }, { pixels: 920, fits: true },
])('on a page of $pixels pixels a list of 660 beside the menu stands whole: $fits', ({ pixels, fits }) => {
  screenOf(pixels);
  expect(renderHook(() => useSharedWidth(LARGE)).result.current.fits).toBe(fits);
});

test('a list wider than a large screen keeps its columns there and folds on a smaller one', () => {
  const wider = LARGE.map((column) => ({ ...column, width: proportional(1, { minWidth: 500 }) }));
  const fits = (pixels: number) => { screenOf(pixels); return renderHook(() => useSharedWidth(wider)).result.current.fits; };
  expect([fits(1023), fits(1024)]).toEqual([false, true]);
});

test('a table of figures keeps its columns on a narrow screen', () => {
  screenWith('(max-width: 40rem)');
  render(<FigureTable<Row> aria-label="Figures" idKey="id" data={ROWS} columns={COLUMNS} />);
  expect(screen.getAllByRole('columnheader')).toHaveLength(COLUMNS.length);
});

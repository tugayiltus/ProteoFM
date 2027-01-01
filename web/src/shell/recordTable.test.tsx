import type { TableColumn } from '@astryxdesign/core/Table';
import { render, screen } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { DetailColumns } from './DetailColumns';
import { RecordTable } from './RecordTable';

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
  const wide = window.matchMedia('print');
  vi.spyOn(window, 'matchMedia').mockImplementation((media) => ({ ...wide, media, matches: media === '(max-width: 40rem)' }));
  show();
  expect(screen.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Name']);
  expect(screen.getAllByRole('cell').map(({ textContent }) => textContent)).toEqual([
    'PumpStateOpenPlacePlace of one', 'FanState–PlacePlace of two',
  ]);
});

/** A screen on which only these media queries hold. */
const screenWith = (...queries: string[]) => {
  const other = window.matchMedia('print');
  vi.spyOn(window, 'matchMedia').mockImplementation((media) => ({ ...other, media, matches: queries.includes(media) }));
};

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

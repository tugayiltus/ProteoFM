import type { TableColumn } from '@astryxdesign/core/Table';
import { render, screen } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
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

import { expect, test } from 'vitest';
import { dimensionsOf, moved, previewFilter, resized, shapesOf, stepsOf } from './draft';

test('a card moves to another place and the others keep their order', () => {
  expect(moved(['a', 'b', 'c', 'd'], 0, 2)).toEqual(['b', 'c', 'a', 'd']);
  expect(moved(['a', 'b', 'c', 'd'], 3, 0)).toEqual(['d', 'a', 'b', 'c']);
  expect(moved(['a', 'b'], 1, 1)).toEqual(['a', 'b']);
});

test('a size ends at the smallest and at the widest', () => {
  expect(resized('Small', 1)).toBe('Medium');
  expect(resized('Small', -1)).toBe('Small');
  expect(resized('Medium', 9)).toBe('Full');
});

test('a pull of one column is one size', () => {
  expect(stepsOf('Small', 250, 240)).toBe(1);
  expect(stepsOf('Full', 1000, -520)).toBe(-2);
  expect(stepsOf('Medium', 500, 40)).toBe(0);
  expect(stepsOf('Medium', 0, 40)).toBe(0);
});

test('only shapes that the report can fill are offered', () => {
  expect(shapesOf({ dimensions: ['Site', 'Day'], fold: 'Sum' })).toEqual(['Number', 'Table', 'Ring', 'Column', 'Line']);
  expect(shapesOf({ dimensions: ['Site'], fold: 'Share' })).toEqual(['Number', 'Table', 'Column']);
  expect(shapesOf({ dimensions: [], fold: 'Sum' })).toEqual(['Number', 'Table']);
  expect(dimensionsOf({ dimensions: ['Site', 'Month'] }, 'Line')).toEqual(['Month']);
});

test('the last days end today and the next days start today', () => {
  const card = { filter: { facilityId: 'one' }, days: 7 };
  expect(previewFilter(card, { looksAhead: false }, '2027-01-04')).toEqual({ facilityId: 'one', from: '2026-12-29', to: '2027-01-04' });
  expect(previewFilter(card, { looksAhead: true }, '2027-01-04')).toEqual({ facilityId: 'one', from: '2027-01-04', to: '2027-01-10' });
  expect(previewFilter({ ...card, days: null }, { looksAhead: true }, '2027-01-04')).toEqual({ facilityId: 'one' });
});

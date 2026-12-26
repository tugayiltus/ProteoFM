import { expect, test } from 'vitest';
import { fromData, toData } from './markData';
import {
  COLORS, MARK_COLORS, MOST_LETTERS, boxOf, directionOf, isLongEnough, linesOf, moved, newLine, newText, nextId, rowsOf, spotOf, wordsOf,
  writingOf, type LineMark, type Mark,
} from './marks';
import { pathOf, placeIn } from './points';
import { begin, change, redo, undo } from './steps';
import { inkOf, isName, isSignature } from './strokes';

const SIZE = { width: 2000, height: 1000 };
const arrow = newLine(1, 'arrow', 'red', { x: 0.2, y: 0.5 }, { x: 0.6, y: 0.5 });

/** The contrast of two colors as WCAG counts it. */
function contrastOf(one: string, other: string) {
  const light = (color: string) => [1, 3, 5]
    .map((start) => parseInt(color.slice(start, start + 2), 16) / 255)
    .map((part) => (part <= 0.04045 ? part / 12.92 : ((part + 0.055) / 1.055) ** 2.4))
    .reduce((sum, part, index) => sum + part * ([0.2126, 0.7152, 0.0722][index] ?? 0), 0);
  const [low = 0, high = 0] = [light(one), light(other)].sort((a, b) => a - b);
  return (high + 0.05) / (low + 0.05);
}

test('a place is a part of the frame and never outside of it', () => {
  const frame = { left: 100, top: 50, width: 200, height: 100 };
  expect(placeIn(frame, { clientX: 150, clientY: 100 })).toEqual({ x: 0.25, y: 0.5 });
  expect(placeIn(frame, { clientX: 0, clientY: 900 })).toEqual({ x: 0, y: 1 });
});

test('a line becomes a path, and a single point becomes a dot', () => {
  expect(pathOf([[{ x: 1, y: 2 }, { x: 3, y: 4 }], [{ x: 5, y: 6 }]])).toBe('M1.00 2.00 L3.00 4.00 M5.00 6.00 L5.00 6.00');
  expect(pathOf([])).toBe('');
});

test('steps go back and forth, and a new change ends the way forth', () => {
  const changed = change(change(begin('a'), 'b'), 'c');
  expect(undo(undo(changed)).now).toBe('a');
  expect(undo(begin('a')).now).toBe('a');
  expect(redo(undo(changed)).now).toBe('c');
  expect(redo(change(undo(changed), 'd')).now).toBe('d');
});

test('steps with the same name count as one, until something else happens', () => {
  const nudged = change(change(change(begin(0), 1, 'move'), 2, 'move'), 3, 'move');
  expect(undo(nudged).now).toBe(0);
  const later = change(change(nudged, 4), 5, 'move');
  expect(undo(later).now).toBe(4);
  expect(undo(change(undo(nudged), 9, 'move')).now).toBe(0);
});

test('an arrow has its head at the end, inside of its own length', () => {
  const [shaft, head] = linesOf(arrow, SIZE);
  expect(shaft).toEqual([{ x: 400, y: 500 }, { x: 1200, y: 500 }]);
  expect(head).toHaveLength(3);
  expect(head?.[1]).toEqual({ x: 1200, y: 500 });
  expect(head?.[0]?.x).toBeCloseTo(1200 - 50 * Math.cos(Math.PI / 6));
  expect(head?.[0]?.y).toBeCloseTo(1000 - (head?.[2]?.y ?? 0));

  const short = linesOf({ ...arrow, to: { x: 0.21, y: 0.5 } }, SIZE)[1];
  expect(short?.[0]?.x).toBeGreaterThan(400);
  expect(linesOf({ ...arrow, kind: 'line' }, SIZE)).toHaveLength(1);
});

test('a whole line keeps its length at the edge', () => {
  const right = moved(arrow, 'whole', { x: 0.9, y: 0.1 }, SIZE) as LineMark;
  expect(right.to.x).toBeCloseTo(1);
  expect(right.from.x).toBeCloseTo(0.6);
  expect(right.to.y).toBeCloseTo(0.6);
  expect(arrow.from).toEqual({ x: 0.2, y: 0.5 });
});

test('one end moves alone, but never onto the other', () => {
  expect(moved(arrow, 'to', { x: 0, y: -0.9 }, SIZE)).toMatchObject({ from: arrow.from, to: { x: 0.6, y: 0 } });
  expect(moved(arrow, 'from', { x: 0.4, y: 0 }, SIZE)).toBe(arrow);
  expect(isLongEnough({ x: 0.5, y: 0.5 }, { x: 0.51, y: 0.5 })).toBe(false);
});

test('a text stays inside of the photo', () => {
  const text = newText(1, 'blue', { x: 0, y: 1 }, '  leaks \n here ', SIZE);
  expect(text.words).toBe('leaks here');
  const box = boxOf(text, SIZE);
  expect(box.x).toBeCloseTo(0);
  expect(box.y + box.height).toBeCloseTo(SIZE.height);
  expect(moved(text, 'whole', { x: 5, y: 0 }, SIZE)).toMatchObject({ at: { x: 1 - box.width / SIZE.width / 2 } });
  expect(writingOf(text, SIZE)[0]?.x).toBeCloseTo(box.x + box.width / 2);
});

test('a long text goes on in the next row, also inside of a word', () => {
  expect(rowsOf('The pump leaks at the lower seal')).toEqual(['The pump leaks', 'at the lower', 'seal']);
  expect(rowsOf('a'.repeat(20))).toEqual(['a'.repeat(16), 'aaaa']);
  expect([...wordsOf('\u{1F527}'.repeat(80))]).toHaveLength(MOST_LETTERS);
});

test('the letters decide about the direction of a text', () => {
  expect(directionOf('12 \u0645\u0636\u062e\u0629')).toBe('rtl');
  expect(directionOf('12 pumps')).toBe('ltr');
  expect(directionOf('12')).toBe('ltr');
});

test('every color stands out from its own edge, so that it can be seen on each photo', () => {
  expect([...MARK_COLORS].sort()).toEqual(Object.keys(COLORS).sort());
  for (const { fill, edge } of Object.values(COLORS)) {
    expect(contrastOf(fill, edge)).toBeGreaterThanOrEqual(4.5);
  }
});

test('marks get new numbers, and a place has a name', () => {
  expect(nextId([])).toBe(1);
  expect(nextId([{ ...arrow, id: 7 }, arrow])).toBe(8);
  expect([{ x: 0, y: 0 }, { x: 0.5, y: 0.5 }, { x: 1, y: 0.5 }, { x: 0.5, y: 1 }].map(spotOf)).toEqual(['topLeft', 'middle', 'right', 'bottom']);
});

test('a dot, a slip or nothing is no signature', () => {
  const dot = [{ x: 0.5, y: 0.5 }];
  expect(isSignature([])).toBe(false);
  expect(isSignature([dot])).toBe(false);
  expect(isSignature([dot, dot, [{ x: 0.5, y: 0.5 }, { x: 0.52, y: 0.5 }]])).toBe(false);
  expect(isSignature([[{ x: 0.1, y: 0.5 }, { x: 0.2, y: 0.5 }], [{ x: 0.2, y: 0.2 }, { x: 0.2, y: 0.7 }]])).toBe(true);
  expect(inkOf([[{ x: 0, y: 0 }, { x: 0.1, y: 0 }, { x: 0.1, y: 0.5 }]])).toBeCloseTo(300);
});

test('a name needs letters of any script', () => {
  expect(['', '  ', 'X', '..', '12'].some(isName)).toBe(false);
  expect(['Ece Kaya', '\u5f20\u4f1f'].every(isName)).toBe(true);
});

test('the marks go to the server and come back as they were, with numbers of their own', () => {
  const marks: Mark[] = [
    { id: 0, kind: 'arrow', color: 'red', from: { x: 0.1, y: 0.2 }, to: { x: 0.3, y: 0.4 } },
    { id: 1, kind: 'line', color: 'yellow', from: { x: 0, y: 0 }, to: { x: 1, y: 1 } },
    { id: 2, kind: 'text', color: 'white', at: { x: 0.5, y: 0.5 }, words: 'Leak' },
  ];
  expect(toData(marks)).toEqual([
    { kind: 'Arrow', color: 'Red', x: 0.1, y: 0.2, toX: 0.3, toY: 0.4 },
    { kind: 'Line', color: 'Yellow', x: 0, y: 0, toX: 1, toY: 1 },
    { kind: 'Text', color: 'White', x: 0.5, y: 0.5, words: 'Leak' },
  ]);
  expect(fromData(toData(marks))).toEqual(marks);
});

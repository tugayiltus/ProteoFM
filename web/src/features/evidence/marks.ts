import { between, inPixels, type Point, type Size } from './points';

/** Colors of the marks with the edge that keeps them visible on every photo. They belong to the picture, not to the theme. */
export const COLORS = {
  red: { fill: '#c81e1e', edge: '#ffffff' },
  yellow: { fill: '#ffd60a', edge: '#000000' },
  blue: { fill: '#1d4ed8', edge: '#ffffff' },
  white: { fill: '#ffffff', edge: '#000000' },
} as const;

export type MarkColor = keyof typeof COLORS;
export const MARK_COLORS = ['red', 'yellow', 'blue', 'white'] as const satisfies readonly MarkColor[];

export interface LineMark {
  id: number;
  kind: 'arrow' | 'line';
  color: MarkColor;
  from: Point;
  to: Point;
}

export interface TextMark {
  id: number;
  kind: 'text';
  color: MarkColor;
  /** The middle of the text. */
  at: Point;
  words: string;
}

/** A mark lies beside the photo and never changes it. Its places are parts of the width and height of the upright photo. */
export type Mark = LineMark | TextMark;
export type MarkKind = Mark['kind'];
export type MarkPart = 'whole' | 'from' | 'to';

export const MOST_LETTERS = 60;
const LETTERS_IN_A_ROW = 16;

// Parts of the shorter side of the photo.
const STROKE = 0.01;
const HEAD = 0.05;
const LETTER = 0.06;
const ROW_HEIGHT = 1.25;
/** The width that a letter of average width needs at most, as a part of its height. */
const LETTER_WIDTH = 0.65;
/** The place of the line under the letters inside of a row. */
const BASELINE = 0.9;
const HEAD_ANGLE = Math.PI / 6;
const LONGEST_HEAD = 0.6;
/** A shorter line is a slip of the finger. */
const SHORTEST_LINE = 0.03;

const HALF = 0.5;
const QUARTER = 0.25;
const THIRD = 1 / 3;

const shortSide = ({ width, height }: Size) => Math.min(width, height);
export const strokeOf = (size: Size) => shortSide(size) * STROKE;
export const letterOf = (size: Size) => shortSide(size) * LETTER;

export const nextId = (marks: readonly Mark[]) => Math.max(0, ...marks.map(({ id }) => id)) + 1;

export const isLongEnough = (from: Point, to: Point) => Math.hypot(to.x - from.x, to.y - from.y) >= SHORTEST_LINE;

/** The words as the picture shows them: without empty space around them and not longer than allowed. */
export const wordsOf = (text: string) => [...text.replace(/\s+/g, ' ').trim()].slice(0, MOST_LETTERS).join('').trim();

/** The words in rows. A word that is longer than a row goes on in the next one. */
export function rowsOf(words: string): string[] {
  const rows: string[] = [];
  let row = '';
  for (const word of words.split(' ')) {
    const letters = [...word];
    while (letters.length > 0) {
      const piece = letters.splice(0, LETTERS_IN_A_ROW).join('');
      const longer = row === '' ? piece : `${row} ${piece}`;
      if ([...longer].length <= LETTERS_IN_A_ROW) {
        row = longer;
      } else {
        rows.push(row);
        row = piece;
      }
    }
  }

  return [...rows, row];
}

const RIGHT_TO_LEFT = /[\p{Script=Hebrew}\p{Script=Arabic}\p{Script=Syriac}\p{Script=Thaana}\p{Script=Nko}]/u;

/** The first letter decides about the direction of a text, whatever the direction of the page is. */
export const directionOf = (words: string) => (RIGHT_TO_LEFT.test(/\p{L}/u.exec(words)?.[0] ?? '') ? 'rtl' : 'ltr');

/** The space of a text in pixels, estimated in the same way everywhere because a browser measures only what it has drawn. */
export function boxOf(mark: TextMark, size: Size) {
  const rows = rowsOf(mark.words);
  const letter = letterOf(size);
  const width = Math.max(...rows.map((row) => [...row].length)) * letter * LETTER_WIDTH;
  const height = rows.length * letter * ROW_HEIGHT;
  const middle = inPixels(mark.at, size);
  return { x: middle.x - width / 2, y: middle.y - height / 2, width, height };
}

/** The rows of a text with the places in pixels where their middle stands on the line. */
export function writingOf(mark: TextMark, size: Size) {
  const box = boxOf(mark, size);
  const rowHeight = letterOf(size) * ROW_HEIGHT;
  return rowsOf(mark.words).map((row, index) => ({ row, x: box.x + box.width / 2, y: box.y + (index + BASELINE) * rowHeight }));
}

/** The lines of an arrow or a line in pixels. */
export function linesOf(mark: LineMark, size: Size): Point[][] {
  const from = inPixels(mark.from, size);
  const to = inPixels(mark.to, size);
  if (mark.kind === 'line') {
    return [[from, to]];
  }

  const angle = Math.atan2(to.y - from.y, to.x - from.x);
  const head = Math.min(shortSide(size) * HEAD, Math.hypot(to.x - from.x, to.y - from.y) * LONGEST_HEAD);
  const wing = (side: number): Point => ({
    x: to.x - head * Math.cos(angle + side * HEAD_ANGLE),
    y: to.y - head * Math.sin(angle + side * HEAD_ANGLE),
  });
  return [[from, to], [wing(1), to, wing(-1)]];
}

/** Keeps a text inside of the photo. */
function inside(mark: TextMark, size: Size): TextMark {
  const box = boxOf(mark, size);
  const keep = (value: number, space: number) => (space >= 1 ? HALF : between(value, space / 2, 1 - space / 2));
  return { ...mark, at: { x: keep(mark.at.x, box.width / size.width), y: keep(mark.at.y, box.height / size.height) } };
}

export const newLine = (id: number, kind: LineMark['kind'], color: MarkColor, from: Point, to: Point): LineMark => ({ id, kind, color, from, to });

export const newText = (id: number, color: MarkColor, at: Point, text: string, size: Size): TextMark =>
  inside({ id, kind: 'text', color, at, words: wordsOf(text) }, size);

/** Where a line lies that nobody has drawn: from the left to the right around the middle. */
export const MIDDLE_LINE = { from: { x: QUARTER, y: HALF }, to: { x: 1 - QUARTER, y: HALF } } as const;
export const MIDDLE: Point = { x: HALF, y: HALF };

/** A mark in another place, never outside of the photo. A line that would become a dot stays as it is. */
export function moved(mark: Mark, part: MarkPart, by: Point, size: Size): Mark {
  if (mark.kind === 'text') {
    return inside({ ...mark, at: { x: mark.at.x + by.x, y: mark.at.y + by.y } }, size);
  }

  if (part !== 'whole') {
    const end = { x: between(mark[part].x + by.x, 0, 1), y: between(mark[part].y + by.y, 0, 1) };
    const next = { ...mark, [part]: end };
    return isLongEnough(next.from, next.to) ? next : mark;
  }

  // The whole line stops as soon as one end touches the edge, so that it keeps its length and direction.
  const along = (axis: 'x' | 'y') => {
    const ends = [mark.from[axis], mark.to[axis]];
    return between(by[axis], -Math.min(...ends), 1 - Math.max(...ends));
  };
  const step = { x: along('x'), y: along('y') };
  const shift = ({ x, y }: Point): Point => ({ x: x + step.x, y: y + step.y });
  return { ...mark, from: shift(mark.from), to: shift(mark.to) };
}

/** The place that stands for a mark when it is moved. */
export function anchorOf(mark: Mark, part: MarkPart): Point {
  if (mark.kind === 'text') {
    return mark.at;
  }

  return part === 'whole' ? { x: (mark.from.x + mark.to.x) / 2, y: (mark.from.y + mark.to.y) / 2 } : mark[part];
}

const SPOTS = [
  ['topLeft', 'top', 'topRight'],
  ['left', 'middle', 'right'],
  ['bottomLeft', 'bottom', 'bottomRight'],
] as const;
export type Spot = (typeof SPOTS)[number][number];

/** The ninth of the photo that a place lies in, for people who hear where a mark is. */
export function spotOf({ x, y }: Point): Spot {
  const third = (value: number) => (value < THIRD ? 0 : value > 1 - THIRD ? 2 : 1);
  return SPOTS[third(y)][third(x)];
}

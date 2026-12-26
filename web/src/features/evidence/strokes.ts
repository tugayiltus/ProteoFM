import { inPixels, type Point } from './points';

/** What a finger, pen or mouse draws between touching and leaving the field. */
export type Stroke = readonly Point[];

/** The field in points of the picture. */
export const SIGNATURE_SIZE = { width: 1000, height: 400 };
export const INK_WIDTH = 6;
/** Less ink than this is a dot or a slip of the finger. */
const LEAST_INK = 150;
/** A name has at least this many letters. */
const LEAST_LETTERS = 2;

/** The length of everything that is drawn, in points of the picture. */
export const inkOf = (strokes: readonly Stroke[]) => strokes.reduce((sum, stroke) => sum + stroke.slice(1).reduce((length, point, index) => {
  const to = inPixels(point, SIGNATURE_SIZE);
  const from = inPixels(stroke[index] ?? point, SIGNATURE_SIZE);
  return length + Math.hypot(to.x - from.x, to.y - from.y);
}, 0), 0);

export const isSignature = (strokes: readonly Stroke[]) => inkOf(strokes) >= LEAST_INK;

export const isName = (name: string) => (name.match(/\p{L}/gu) ?? []).length >= LEAST_LETTERS;

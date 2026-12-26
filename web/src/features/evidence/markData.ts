import type { components } from '../../api/schema';
import type { Mark, MarkColor, MarkKind } from './marks';

export type PhotoMark = components['schemas']['PhotoMark'];

const COLORS = { red: 'Red', yellow: 'Yellow', blue: 'Blue', white: 'White' } as const satisfies Record<MarkColor, PhotoMark['color']>;
const COLOR_NAMES = { Red: 'red', Yellow: 'yellow', Blue: 'blue', White: 'white' } as const satisfies Record<PhotoMark['color'], MarkColor>;
const KINDS = { arrow: 'Arrow', line: 'Line', text: 'Text' } as const satisfies Record<MarkKind, PhotoMark['kind']>;

/** The most marks that the server keeps with one photo. */
export const MOST_MARKS = 100;

/** The marks as the server keeps them beside the picture. */
export const toData = (marks: readonly Mark[]): PhotoMark[] => marks.map((mark) => (
  mark.kind === 'text'
    ? { kind: KINDS[mark.kind], color: COLORS[mark.color], ...mark.at, words: mark.words }
    : { kind: KINDS[mark.kind], color: COLORS[mark.color], ...mark.from, toX: mark.to.x, toY: mark.to.y }
));

/** Marks of the server for the words of the page. */
export const fromData = (marks: readonly PhotoMark[]): Mark[] => marks.map(({ kind, color, x, y, toX, toY, words }, id) => (
  kind === 'Text'
    ? { id, kind: 'text', color: COLOR_NAMES[color], at: { x, y }, words: words ?? '' }
    : { id, kind: kind === 'Arrow' ? 'arrow' : 'line', color: COLOR_NAMES[color], from: { x, y }, to: { x: toX ?? x, y: toY ?? y } }
));

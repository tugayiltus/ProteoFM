import { proportional, resolveColumnWidths, type TableColumn } from '@astryxdesign/core/Table';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { use } from 'react';
import { TakenWidth } from './groupForm';

type Row = Record<string, unknown>;

/** What the menu and the edges take from a page without facts at its side, in pixels. */
const MENU_WIDTH = 260;

/** Below the first width the menu is closed and takes nothing. From the second one on a wide list scrolls instead of folding. */
const MENU_SCREEN = 768;
const LARGE_SCREEN = 1024;

/** How far the columns shrink when even their least widths are too much together. A longer text then takes one more line. */
const SMALLEST_SHARE = 0.7;

/** What one letter of a header takes, and the edges of its cell, in pixels. */
const LETTER_WIDTH = 8;
const CELL_EDGES = 24;

/** The text of a button or a badge takes no second line, so the columns that hold them never shrink. */
const RIGID = new Set([
  'actions', 'base', 'copy', 'correct', 'criticality', 'decide', 'isInForce', 'isWithinTolerance', 'needsReview', 'outcome', 'review', 'score', 'state', 'status',
  'visited',
]);

/** A header breaks between words, never inside one, so a column is at least as wide as the longest word of its header. */
const headerWidth = (header: unknown) => (
  typeof header === 'string' ? Math.max(...header.split(/[\s-]/).map(({ length }) => length)) * LETTER_WIDTH + CELL_EDGES : 0
);

const withWholeHeaders = <T extends Row>(columns: TableColumn<T>[]) => columns.map((column) => {
  const { header, width } = column;
  return width?.type === 'proportional' && headerWidth(header) > (width.minWidth ?? 0)
    ? { ...column, width: { ...width, minWidth: headerWidth(header) } }
    : column;
});

/**
 * The same columns for a place without room to spare. The space is shared by the least widths, so no column with a small share and a
 * large least width makes the whole table wider than the sum of what its columns need.
 */
const tight = <T extends Row>(columns: TableColumn<T>[], share = 1) => columns.map((column) => {
  const own = column.width?.type === 'proportional' ? column.width.minWidth ?? 0 : 0;
  const least = RIGID.has(column.key) ? own : Math.max(own * share, Math.min(own, headerWidth(column.header)));
  return least > 0 ? { ...column, width: proportional(least, { minWidth: least }) } : column;
});

const widthOf = <T extends Row>(columns: TableColumn<T>[]) => resolveColumnWidths(columns).tableMinWidth;

/** The screens on which a table of this width on a page without facts at its side is neither whole nor large enough to scroll in. */
const tooNarrowFor = (width: number) => [
  `(max-width: ${Math.min(width, MENU_SCREEN) - 1}px)`,
  `(min-width: ${MENU_SCREEN}px) and (max-width: ${Math.min(width + MENU_WIDTH, LARGE_SCREEN) - 1}px)`,
].join(', ');

/** The columns of a table with the widths that fit the screen, and whether they fit there at all. */
export function useSharedWidth<T extends Row>(given: TableColumn<T>[]) {
  const columns = withWholeHeaders(given);
  const taken = use(TakenWidth);
  const around = taken || MENU_WIDTH;
  const hasRoom = useMediaQuery(`(min-width: ${widthOf(columns) + around}px)`);
  const hasLeastRoom = useMediaQuery(`(min-width: ${widthOf(tight(columns)) + around}px)`);
  const shared = hasRoom ? columns : tight(columns, hasLeastRoom ? 1 : SMALLEST_SHARE);
  const isTooNarrow = useMediaQuery(tooNarrowFor(widthOf(shared)));
  const fitsBeside = useMediaQuery(`(min-width: ${widthOf(shared) + taken}px)`);
  return { shared, fits: taken === 0 ? !isTooNarrow : fitsBeside };
}

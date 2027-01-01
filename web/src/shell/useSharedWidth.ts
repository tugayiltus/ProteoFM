import { proportional, resolveColumnWidths, type TableColumn } from '@astryxdesign/core/Table';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { use } from 'react';
import { TakenWidth } from './groupForm';

type Row = Record<string, unknown>;

/** What the menu and the edges take from a page without facts at its side, in pixels. */
const MENU_WIDTH = 260;

/** How far the columns shrink when even their least widths are too much together. A longer text then takes one more line. */
const SMALLEST_SHARE = 0.75;

/** The text of a button or a badge takes no second line, so the columns that hold them never shrink. */
const RIGID = new Set(['actions', 'state', 'status', 'outcome', 'review', 'isInForce', 'isWithinTolerance']);

/**
 * The same columns for a place without room to spare. The space is shared by the least widths, so no column with a small share and a
 * large least width makes the whole table wider than the sum of what its columns need.
 */
const tight = <T extends Row>(columns: TableColumn<T>[], share = 1) => columns.map((column) => {
  const own = column.width?.type === 'proportional' ? column.width.minWidth ?? 0 : 0;
  const least = RIGID.has(column.key) ? own : own * share;
  return least > 0 ? { ...column, width: proportional(least, { minWidth: least }) } : column;
});

const widthOf = <T extends Row>(columns: TableColumn<T>[]) => resolveColumnWidths(columns).tableMinWidth;

/** The columns of a table with the widths that fit the screen, and whether they fit beside the facts of a record. */
export function useSharedWidth<T extends Row>(columns: TableColumn<T>[]) {
  const taken = use(TakenWidth);
  const around = taken || MENU_WIDTH;
  const hasRoom = useMediaQuery(`(min-width: ${widthOf(columns) + around}px)`);
  const hasLeastRoom = useMediaQuery(`(min-width: ${widthOf(tight(columns)) + around}px)`);
  const shared = hasRoom ? columns : tight(columns, hasLeastRoom ? 1 : SMALLEST_SHARE);
  const fits = useMediaQuery(`(min-width: ${widthOf(shared) + taken}px)`) || taken === 0;
  return { shared, fits };
}

import type { components } from '../../api/schema';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { MEASURES, type ReportDimension, type ReportFilter, type ReportMeasure } from '../reportCatalogue/result';
import type { DashboardCard } from './dashboards';

type Shape = DashboardCard['shape'];
type Size = DashboardCard['size'];
export type DashboardContent = Omit<components['schemas']['DashboardChange'], 'version'>;

/** What the server takes at most. */
export const MOST_CARDS = 24;
export const LONGEST_REFRESH = 1440;
export const LONGEST_TITLE = 200;

export const SIZES = ['Small', 'Medium', 'Wide', 'Full'] as const satisfies readonly Size[];
export const COLORS = ['Neutral', 'Accent', 'Good', 'Warning', 'Critical'] as const satisfies readonly DashboardCard['color'][];
export const CARD_MEASURES = Object.keys(MEASURES) as ReportMeasure[];
export const EMPTY_DASHBOARD: DashboardContent = { name: '', sharedWith: null, cards: [] };

const isTime = (dimension: ReportDimension) => dimension === 'Day' || dimension === 'Month';

/** The groups that a shape can show. A line needs an order in time. A single number has no groups. */
export function dimensionsOf({ dimensions }: Pick<ReportItem, 'dimensions'>, shape: Shape): readonly ReportDimension[] {
  if (shape === 'Number') {
    return [];
  }

  return shape === 'Line' ? dimensions.filter(isTime) : dimensions;
}

export const needsDimension = (shape: Shape) => shape === 'Ring' || shape === 'Column' || shape === 'Line';

/** The shapes that fit a report. Only the parts of a sum make a whole, so only a sum can be a ring. */
export function shapesOf(report: Pick<ReportItem, 'dimensions' | 'fold'>): readonly Shape[] {
  return (['Number', 'Table', 'Ring', 'Column', 'Line'] as const).filter((shape) => (
    (!needsDimension(shape) || dimensionsOf(report, shape).length > 0) && (shape !== 'Ring' || report.fold === 'Sum')
  ));
}

/** The list with one entry at another place. The others keep their order. */
export function moved<T>(list: readonly T[], from: number, to: number): T[] {
  const entry = list.slice(from, from + 1);
  const others = list.filter((_, position) => position !== from);
  return [...others.slice(0, to), ...entry, ...others.slice(to)];
}

/** The size some steps wider or narrower, as far as there are sizes. */
export function resized(size: Size, steps: number): Size {
  const position = Math.min(Math.max(SIZES.indexOf(size) + steps, 0), SIZES.length - 1);
  return SIZES[position] ?? size;
}

/** How many sizes a pull at the edge of a card means. A small card is one column wide, and each size adds one. */
export const stepsOf = (size: Size, width: number, distance: number) => (
  width > 0 ? Math.round(distance / (width / (SIZES.indexOf(size) + 1))) : 0
);

const shiftedDay = (day: string, days: number) => {
  const date = new Date(`${day}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, day.length);
};

/** The question of a card that is not saved yet. The server counts the last days of a saved card in the same way. */
export function previewFilter({ filter, days }: Pick<DashboardCard, 'filter' | 'days'>, { looksAhead }: Pick<ReportItem, 'looksAhead'>, today: string): ReportFilter {
  if (days === null) {
    return filter;
  }

  return looksAhead ? { ...filter, from: today, to: shiftedDay(today, days - 1) } : { ...filter, from: shiftedDay(today, 1 - days), to: today };
}

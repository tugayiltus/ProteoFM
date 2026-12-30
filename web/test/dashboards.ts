import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { NORTH } from './people';
import { COMPLETED_WORK, figure, LATE_WORK, ON_TIME, RESULT, USED_PARTS } from './reportCatalogue';

type Schemas = components['schemas'];
export type DashboardItem = Schemas['DashboardItem'];
export type DashboardCard = Schemas['DashboardCard'];
export type DashboardCardResult = Schemas['DashboardCardResult'];
type ReportItem = Schemas['ReportItem'];

export const DASHBOARDS = `/orgs/${NORTH.id}/dashboards`;
const id = (last: string) => `0199b3a0-0000-7000-8000-00000000da${last}`;

const card = (more: Partial<DashboardCard> & Pick<DashboardCard, 'id' | 'reportId'>): DashboardCard => ({
  title: null, shape: 'Number', measure: 'Value', dimension: null, size: 'Small', color: 'Neutral', refreshMinutes: null, target: null, isTargetLimit: false,
  filter: {}, days: null, comparesBefore: false, ...more,
});
const itemOf = (one: DashboardCard, { name, obstacle }: ReportItem) => ({ card: one, reportName: name, obstacle });

/** One card of each shape, one that nobody can answer for this person, and one with every setting. */
export const NUMBER_CARD = card({
  id: id('11'), reportId: ON_TIME.id, title: 'Repairs in time', color: 'Warning', target: 90, days: 30, comparesBefore: true, refreshMinutes: 5,
});
export const TABLE_CARD = card({ id: id('12'), reportId: LATE_WORK.id, shape: 'Table', dimension: 'Site', size: 'Medium' });
export const RING_CARD = card({ id: id('13'), reportId: COMPLETED_WORK.id, title: 'Work of the sites', shape: 'Ring', dimension: 'Site', size: 'Medium' });
export const COLUMN_CARD = card({ id: id('14'), reportId: COMPLETED_WORK.id, title: 'Work of each month', shape: 'Column', dimension: 'Month', size: 'Wide' });
export const LINE_CARD = card({ id: id('15'), reportId: COMPLETED_WORK.id, title: 'Work of each day', shape: 'Line', dimension: 'Day', size: 'Full', color: 'Accent' });
export const CLOSED_CARD = card({ id: id('16'), reportId: USED_PARTS.id });

export const MORNING_VIEW: DashboardItem = {
  id: id('01'), name: 'Morning view', sharedWith: 'ViewWorkOrders', isOwn: true, version: 3,
  cards: [
    itemOf(NUMBER_CARD, ON_TIME), itemOf(TABLE_CARD, LATE_WORK), itemOf(RING_CARD, COMPLETED_WORK), itemOf(COLUMN_CARD, COMPLETED_WORK),
    itemOf(LINE_CARD, COMPLETED_WORK), itemOf(CLOSED_CARD, USED_PARTS),
  ],
};
/** Another person made it, so it can be read and not changed. */
export const NIGHT_VIEW: DashboardItem = { ...MORNING_VIEW, id: id('02'), name: 'Night view', isOwn: false, version: 1, cards: [itemOf(TABLE_CARD, LATE_WORK)] };
export const MY_NOTES: DashboardItem = { ...MORNING_VIEW, id: id('03'), name: 'My notes', sharedWith: null, version: 1, cards: [] };
export const ALL_DASHBOARDS = [MORNING_VIEW, NIGHT_VIEW, MY_NOTES];

const summary = ({ id: one, name, sharedWith, isOwn, cards, version }: DashboardItem) => ({ id: one, name, sharedWith, isOwn, cardCount: cards.length, version });

const slice = (key: string, on: string | null, name: string, value: number) => ({ key, on, name, figures: [figure(value)] });
const SLICES = {
  Site: [slice(SITE.id, null, SITE.name, 9), slice(OTHER_SITE.id, null, OTHER_SITE.name, 3)],
  Month: [slice('2026-12-01', '2026-12-01', '', 7), slice('2027-01-01', '2027-01-01', '', 5)],
  Day: [slice('2027-01-03', '2027-01-03', '', 4), slice('2027-01-04', '2027-01-04', '', 8)],
};

/** What the server gives for a card: the filter that it used in the end, and the totals before when the card compares. */
export const answerOf = ({ id: cardId, reportId, dimension, comparesBefore }: DashboardCard, query?: URLSearchParams): DashboardCardResult => {
  const isNow = reportId === LATE_WORK.id;
  const from = isNow ? null : query?.get('from') ?? RESULT.from;
  const to = isNow ? null : query?.get('to') ?? RESULT.to;
  const slices = dimension === 'Site' || dimension === 'Month' || dimension === 'Day' ? SLICES[dimension] : [];
  const totals = reportId === ON_TIME.id ? [figure(80, { numerator: 8, denominator: 10, rows: 10 })] : RESULT.totals;
  return {
    cardId, filter: { from, to, facilityId: query?.get('facilityId') ?? null, teamId: null, assetId: null },
    result: { ...RESULT, id: reportId, from, to, totals, slices, sliceCount: slices.length },
    before: comparesBefore ? [figure(75, { numerator: 6, denominator: 8, rows: 8 })] : null,
  };
};

export const cardRoute = (dashboard: DashboardItem, { id: cardId }: DashboardCard) => `GET ${DASHBOARDS}/${dashboard.id}/cards/${cardId}`;

/** Answers for the list, for each dashboard and for each of their cards. */
export function onDashboards(api: FakeApi, all: readonly DashboardItem[] = ALL_DASHBOARDS): FakeApi {
  api.on({ [`GET ${DASHBOARDS}`]: () => ({ items: all.map(summary), total: all.length }) });
  for (const one of all) {
    api.on({ [`GET ${DASHBOARDS}/${one.id}`]: () => one });
    for (const { card: each } of one.cards) {
      api.on({ [cardRoute(one, each)]: (_body, _path, query) => answerOf(each, query) });
    }
  }

  return api;
}

import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE } from './locations';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { DRIP, PUMP_CHECK } from './workOrders';

export type ReportItem = components['schemas']['ReportItem'];
export type ReportResult = components['schemas']['ReportResult'];
export type ReportFigure = components['schemas']['ReportFigure'];
type ReportRow = components['schemas']['ReportRow'];

export const CATALOGUE = `/orgs/${NORTH.id}/report-catalogue`;
const YEAR = 366;

export const COMPLETED_WORK: ReportItem = {
  id: 'R02', group: 'Operations', name: 'Completed work', description: 'Work that was closed in the period.', fold: 'Sum', unit: 'Count', source: 'work_orders',
  timeField: 'closed_at', time: 'Days', subject: 'WorkOrder', hasTeam: true, hasAsset: true, dimensions: ['Site', 'Team', 'Asset', 'Kind', 'Day', 'Month'],
  looksAhead: false, longestRange: YEAR, obstacle: null,
};
/** It shows how things are now, so it takes no days. */
export const LATE_WORK: ReportItem = {
  ...COMPLETED_WORK, id: 'R04', name: 'Late work', description: 'Open work whose target has passed.', timeField: null, time: 'Now',
  dimensions: ['Site', 'Team', 'Asset', 'Kind'],
};
export const ON_TIME: ReportItem = {
  ...COMPLETED_WORK, id: 'R07', name: 'Repaired on time', description: 'The share of work that met its target.', fold: 'Share', unit: 'Percent',
  source: 'sla_periods', timeField: 'ended_at',
};
export const USED_PARTS: ReportItem = {
  ...COMPLETED_WORK, id: 'R38', group: 'MaterialAndCost', name: 'Used parts', description: 'Parts that work took from a store.', unit: 'Quantity',
  source: 'stock_movements', timeField: 'moved_at', subject: 'Part', hasTeam: false, hasAsset: false, dimensions: ['Site', 'Kind', 'Day', 'Month'], obstacle: 'NoRight',
};
export const DUE_CONTROLS: ReportItem = {
  ...COMPLETED_WORK, id: 'R31', group: 'Inspection', name: 'Certificates that end', description: 'Days until a certificate ends.', fold: 'Lowest', unit: 'Days',
  source: 'certificates', timeField: 'valid_until', subject: 'Certificate', hasTeam: false, looksAhead: true, dimensions: ['Site', 'Asset', 'Kind', 'Day', 'Month'],
};
export const HEALTH: ReportItem = {
  ...COMPLETED_WORK, id: 'health_risk', group: 'Maintenance', name: 'Health and risk', description: 'Health of the assets.', fold: 'Mean', unit: 'Points',
  source: 'assets', timeField: null, time: 'Now', subject: 'Asset', obstacle: 'NotKept', dimensions: ['Site'],
};
export const REPORTS = [COMPLETED_WORK, LATE_WORK, ON_TIME, HEALTH, DUE_CONTROLS, USED_PARTS];

export const figure = (value: number | null, more: Partial<ReportFigure> = {}): ReportFigure => (
  { unit: null, value, numerator: value ?? 0, denominator: value ?? 0, rows: value ?? 0, hasGaps: false, ...more }
);

const row = (more: Partial<ReportRow>): ReportRow => ({
  id: PUMP_CHECK.id, name: PUMP_CHECK.title, facilityId: SITE.id, facilityName: SITE.name, on: '2027-01-04', teamId: NIGHT.id, teamName: NIGHT.name,
  assetId: BOOSTER.id, assetName: BOOSTER.name, kind: 'Inspection', value: 1, numerator: 1, denominator: 1, unit: null, isPartial: false, ...more,
});

/** Twelve pieces of work, by site. */
export const RESULT: ReportResult = {
  id: COMPLETED_WORK.id, from: '2026-12-06', to: '2027-01-04', readAt: '2027-01-04T09:30:00Z', totals: [figure(12)],
  slices: [
    { key: SITE.id, name: SITE.name, on: null, figures: [figure(9)] },
    { key: OTHER_SITE.id, name: OTHER_SITE.name, on: null, figures: [figure(3)] },
  ],
  sliceCount: 2, isPartial: false,
  rows: { items: [row({}), row({ id: DRIP.id, name: DRIP.title, teamId: null, teamName: null, assetId: null, assetName: null, kind: null })], total: 2 },
};

/** What each question gets: two sites by default, two days when somebody asks for days. */
export const resultOf = (query?: URLSearchParams): ReportResult => {
  const dimension = query?.get('dimension');
  const days = [
    { key: '2027-01-03', name: '', on: '2027-01-03', figures: [figure(4)] }, { key: '2027-01-04', name: '', on: '2027-01-04', figures: [figure(8)] },
  ];
  return {
    ...RESULT, ...(dimension === 'Day' && { slices: days }), ...(!dimension && { slices: [], sliceCount: 0 }),
    from: query?.get('from') ?? RESULT.from, to: query?.get('to') ?? RESULT.to,
  };
};

/** Answers for the catalogue and for each report that can be opened. */
export function onReportCatalogue(api: FakeApi): FakeApi {
  api.on({ [`GET ${CATALOGUE}`]: () => REPORTS });
  for (const { id } of REPORTS.filter(({ obstacle }) => obstacle === null)) {
    api.on({ [`GET ${CATALOGUE}/${id}`]: (_body, _path, query) => ({ ...resultOf(query), id }) });
  }

  return api;
}

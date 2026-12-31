import type { components } from '../src/api/schema';
import { FakeApi } from './fakeApi';
import { OTHER_SITE, SITE, TREE } from './locations';
import { account, NORTH } from './people';
import { DEPARTMENTS, NIGHT, OPERATIONS, TEAMS } from './teams';
import { CLEANING, INSPECTION, WORK_TYPES } from './workCatalog';
import { CAN, DRIP, PUMP_CHECK } from './workOrders';

type OperationViewItem = components['schemas']['OperationViewItem'];
type OperationColumn = components['schemas']['OperationColumn'];
type ColumnId = components['schemas']['OperationColumnId'];
type OperationCell = components['schemas']['OperationCell'];
type OperationRow = components['schemas']['OperationRow'];
type OperationView = components['schemas']['OperationView'];
export type Cells = Partial<Record<ColumnId, OperationCell>>;
type ColumnKind = components['schemas']['OperationColumnKind'];
type FilterField = components['schemas']['OperationFilterField'];

export const OPERATION_ROUTE = `/orgs/${NORTH.id}/reports/operations`;

const KINDS: Readonly<Partial<Record<ColumnId, ColumnKind>>> = {
  WorkType: 'WorkType', Priority: 'Priority', Status: 'Status', MaintenanceStatus: 'MaintenanceStatus', Day: 'Day', Week: 'Day', Periods: 'Number',
  Evidence: 'Number', WorksPerHour: 'Rate', Cost: 'Money', Hour: 'Hour', Month: 'Day', Unit: 'Unit', UsePerHour: 'Rate', UnitPrice: 'Money',
  PaidAmount: 'Money', CostPerUse: 'Money', LateRate: 'Percent', PreviousLateRate: 'Percent', RateDifference: 'Percent', AnsweredRate: 'Percent',
};
const TERMS: readonly ColumnId[] = ['WorkGroup', 'Condition', 'SupplierLink', 'Conformity', 'HoldReason', 'LastAction'];
const NUMBERS: readonly ColumnId[] = [
  'Reopenings', 'Received', 'Used', 'AssetCount', 'AssetsWithHours', 'Intervals', 'ChangeDays', 'Score', 'Answered', 'CriticalFailures', 'FindingCount',
  'Corrected', 'Signatures',
];
const COUNTS: readonly ColumnId[] = [
  'Works', 'Opened', 'Completed', 'Cancelled', 'Open', 'OpenAtEnd', 'Late', 'Unassigned', 'WithoutTime', 'Samples', 'EstimateSamples', 'TargetSamples',
  'DeviationSamples', 'Requests', 'Worked', 'WithTarget', 'PreviousWorks', 'Faults', 'RepeatedFaults', 'PlannedRepeats', 'Reopened', 'Uses',
];

/** A column as the server describes it. */
function column(id: ColumnId): OperationColumn {
  const written = id.endsWith('Minutes') ? 'Minutes' : id.endsWith('At') ? 'Time' : 'Text';
  const kind = COUNTS.includes(id) ? 'Works' : NUMBERS.includes(id) ? 'Number' : TERMS.includes(id) ? 'Term' : KINDS[id] ?? written;
  return { id, kind, opensWorks: kind === 'Works' };
}

const ALL_FILTERS: FilterField[] = ['WorkType', 'Status', 'Priority', 'Department', 'Team', 'Assignee', 'Shift', 'Hour'];

const view = (id: string, reports: string[], columns: ColumnId[], more: Partial<OperationViewItem> = {}): OperationViewItem => ({
  id, reports, columns: columns.map(column), pivot: null, filters: ALL_FILTERS, canSplitByPerson: false, obstacle: null, ...more,
});

export const PRODUCTIVITY = view(
  'OP01', ['R02'], ['Site', 'WorkType', 'Department', 'Team', 'Completed', 'NetMinutes', 'WorksPerHour', 'WithoutTime'],
  { pivot: { rows: ['Site', 'Department', 'Team'], split: 'WorkType', values: ['Completed', 'NetMinutes', 'WorksPerHour'] } },
);
export const SERVICE_JOBS = view('OP02', ['R01', 'R32'], [
  'Number', 'Title', 'Site', 'WorkType', 'Status', 'CalledAt', 'PlannedArrivalAt', 'ArrivedAt', 'StartedAt', 'DeliveredAt', 'ClosedAt', 'Vendor', 'Evidence',
  'Works',
]);
export const PERFORMANCE = view('OP03', ['R07', 'R11'], [
  'WorkType', 'Template', 'ProcedureVersion', 'AssetGroup', 'Person', 'Completed', 'Samples', 'NetMinutes', 'ElapsedMinutes', 'WaitingMinutes',
  'EstimateSamples', 'EstimateMinutes', 'DeviationSamples', 'DeviationMinutes', 'TargetSamples', 'TargetMinutes',
], { canSplitByPerson: true });
export const TREND = view('OP04', ['R01', 'R02', 'R03'], ['Day', 'Opened', 'Completed', 'Cancelled', 'OpenAtEnd']);
/** It is about periods of a plan, so it knows no status of work. */
export const WAITING_MAINTENANCE = view('OP05', ['R13', 'R14'], [
  'Title', 'Asset', 'Site', 'MaintenanceStatus', 'FirstDueAt', 'DueAt', 'Department', 'Team', 'Person', 'Number', 'Periods',
], { filters: ['WorkType', 'Department', 'Team'] });
/** This person may not see what it stands on. */
export const POSTPONED = view('OP06', ['R09'], [
  'Number', 'Title', 'Site', 'WorkType', 'ChangedAt', 'PreviousDueAt', 'DueAt', 'MovedMinutes', 'Reason', 'Department', 'Team', 'Works',
], { obstacle: 'NoRight' });
export const TASKS = view('OP11', ['R01', 'R42'], [
  'Number', 'Title', 'Site', 'WorkType', 'Priority', 'Status', 'Department', 'Team', 'OpenedBy', 'CreatedAt', 'ClosedAt', 'NetMinutes', 'Cost', 'Works',
]);
/** Demand of each hour of the day beside the labour of its shift. */
export const DEMAND = view(
  'V01', ['R01', 'R07', 'R10'], ['Site', 'Hour', 'Shift', 'Requests', 'Opened', 'Worked', 'NetMinutes', 'CapacityMinutes'],
  { pivot: { rows: ['Hour'], split: 'Site', values: ['Requests', 'Opened', 'Worked', 'NetMinutes', 'CapacityMinutes'] } },
);
export const KINDS_OF_WORK = view(
  'V02', ['R01', 'R02'], ['WorkGroup', 'WorkType', 'Site', 'Building', 'Floor', 'Area', 'Works', 'Open', 'Completed'],
  { pivot: { rows: ['Site', 'Building'], split: 'WorkGroup', values: ['Works', 'Open', 'Completed'] } },
);
export const REPEATED = view('V03', ['R20', 'R42'], [
  'Site', 'Asset', 'FaultKind', 'Faults', 'RepeatedFaults', 'PlannedRepeats', 'Reopened', 'Reopenings',
]);
export const LATE_WORK = view('V04', ['R03', 'R05', 'R42'], [
  'Number', 'Title', 'Site', 'WorkType', 'Priority', 'Status', 'FirstDueAt', 'DueAt', 'LeftMinutes', 'Person', 'Late', 'Unassigned', 'Works',
]);
export const CONDITIONS = view('V05', ['R19'], [
  'Asset', 'Site', 'Condition', 'FromAt', 'UntilAt', 'RunningMinutes', 'PlannedStopMinutes', 'UnplannedStopMinutes', 'UnknownMinutes',
], { filters: [] });
export const LATE_TREND = view('V06', ['R03', 'R05'], [
  'Site', 'Building', 'Department', 'Works', 'WithTarget', 'Late', 'LateRate', 'PreviousWorks', 'PreviousLateRate', 'RateDifference',
]);
export const PART_VENDORS = view('V07', ['R20', 'R37', 'R40'], [
  'Site', 'Vendor', 'Part', 'Unit', 'Month', 'Received', 'UnitPrice', 'PaidAmount', 'Used', 'Faults', 'SupplierLink',
], { filters: [] });
export const FINDINGS = view('V08', ['R24', 'R25', 'R26', 'R28'], [
  'HandedInAt', 'Title', 'Site', 'Asset', 'Number', 'Conformity', 'Score', 'Answered', 'AnsweredRate', 'CriticalFailures', 'FindingCount', 'Corrected',
  'CorrectionMinutes', 'Signatures', 'Works',
], { filters: [] });
export const PAUSED = view('A13', ['R09'], [
  'Number', 'Title', 'Site', 'WorkType', 'Priority', 'HoldReason', 'Reason', 'PausedAt', 'PausedMinutes', 'TotalWaitingMinutes', 'LastAction',
  'LastActionAt', 'Team', 'Person', 'DueAt', 'Works',
], { filters: ALL_FILTERS.filter((field) => field !== 'Status') });
export const PART_USE = view('A21', ['R19', 'R37'], [
  'Site', 'AssetGroup', 'AssetCount', 'Part', 'Unit', 'Vendor', 'SupplierLink', 'Uses', 'Used', 'AssetsWithHours', 'RunningMinutes', 'UsePerHour',
  'CostPerUse', 'Intervals', 'ChangeDays',
], { filters: [] });
const INTERVENTIONS = [DEMAND, KINDS_OF_WORK, REPEATED, LATE_WORK, CONDITIONS, LATE_TREND, PART_VENDORS, FINDINGS, PAUSED, PART_USE];

export const VIEWS = [
  PRODUCTIVITY, SERVICE_JOBS, PERFORMANCE, TREND, WAITING_MAINTENANCE, POSTPONED,
  view('OP07', ['R02', 'R03', 'R04'], ['Department', 'Week', 'Works', 'Completed', 'Late']),
  view('OP08', ['R01', 'R03'], ['Site', 'Building', 'Floor', 'Area', 'Works', 'Open', 'Completed']),
  view('OP09', ['R01'], ['WorkType', 'Priority', 'Status', 'Works']),
  view('OP10', ['R03', 'R05'], ['Site', 'Department', 'Team', 'Works', 'Open', 'Unassigned', 'Late']),
  TASKS,
  ...INTERVENTIONS,
];

const ISTANBUL = 'Europe/Istanbul';
const cellsOf = ({ columns }: Pick<OperationView, 'columns'>, cells: Cells): OperationCell[] => columns.map(({ id }) => cells[id] ?? {});
export const text = (value: string): OperationCell => ({ text: value });
export const number = (value: number): OperationCell => ({ value });
export const kind = ({ id, key, name }: typeof INSPECTION): OperationCell => ({ workType: { id, key, name } });

/** An answer with these rows. A person stands in it only after somebody asked for the persons. */
export function answerOf(
  { id, columns: all, pivot }: OperationViewItem, totals: Cells, rows: (Pick<OperationRow, 'key'> & Partial<OperationRow> & { of: Cells })[],
  { byPerson = false, ...more }: Partial<OperationView> & { byPerson?: boolean } = {},
): OperationView {
  const columns = all.filter((one) => one.id !== 'Person' || byPerson || id !== 'OP03');
  return {
    id, asOf: '2027-01-05T09:00:00Z', from: '2026-12-07', fromTime: null, to: '2027-01-05', toTime: null, hidesPersons: false, columns, pivot,
    totals: cellsOf({ columns }, totals),
    rows: {
      items: rows.map(({ of, ...row }) => ({ timeZone: null, workOrderId: null, inspectionId: null, actions: null, ...row, cells: cellsOf({ columns }, of) })),
      total: rows.length,
    },
    ...more,
  };
}

const NO_TIME: OperationCell = { gap: 'NoTime' };
const NIGHT_WORK: Cells = { Site: text(SITE.name), Department: text(OPERATIONS.name), Team: text(NIGHT.name) };
/** Four works in two hours are two an hour. Work without time has no rate. */
export const PRODUCTIVITY_ANSWER = answerOf(PRODUCTIVITY, {
  Completed: number(9), NetMinutes: number(180), WorksPerHour: number(2), WithoutTime: number(4),
}, [
  { key: 'main-inspection', of: { ...NIGHT_WORK, WorkType: kind(INSPECTION), Completed: number(4), NetMinutes: number(120), WorksPerHour: number(2), WithoutTime: number(0) } },
  { key: 'main-cleaning', of: { ...NIGHT_WORK, WorkType: kind(CLEANING), Completed: number(3), NetMinutes: NO_TIME, WorksPerHour: NO_TIME, WithoutTime: number(3) } },
  { key: 'west-inspection', of: { Site: text(OTHER_SITE.name), WorkType: kind(INSPECTION), Completed: number(2), NetMinutes: number(60), WorksPerHour: number(1), WithoutTime: number(1) } },
]);

/** Two people worked twenty minutes together, and the work waited ten minutes before that. */
const SHARED_WORK: Cells = {
  Completed: number(1), Samples: number(1), NetMinutes: number(40), ElapsedMinutes: number(30), WaitingMinutes: number(10), EstimateSamples: number(1),
  EstimateMinutes: number(45), DeviationSamples: number(1), DeviationMinutes: number(-5), TargetSamples: number(0), TargetMinutes: { gap: 'NoTarget' },
};
const PUMP_WORK: Cells = { ...SHARED_WORK, WorkType: kind(INSPECTION), Template: text('Pump round'), AssetGroup: text('Pumps') };
export const performanceAnswer = (byPerson: boolean) => answerOf(PERFORMANCE, SHARED_WORK, byPerson
  ? [CAN.name, 'Deniz Kaya'].map((name) => ({ key: name, of: { ...PUMP_WORK, Person: text(name), NetMinutes: number(20), DeviationMinutes: { gap: 'NotComparable' } } }))
  : [{ key: 'pump-round', of: PUMP_WORK }], { byPerson });

export const MAINTENANCE_ANSWER = answerOf(WAITING_MAINTENANCE, { Periods: number(1) }, [{
  key: 'pump-january', timeZone: ISTANBUL, of: {
    Title: text('Monthly pump check'), Asset: text('Booster pump'), Site: text(SITE.name), MaintenanceStatus: { maintenanceStatus: 'Late' },
    FirstDueAt: { at: '2026-12-30T06:00:00Z' }, DueAt: { at: '2027-01-02T06:00:00Z' }, Department: text(OPERATIONS.name), Person: { gap: 'NoRight' }, Periods: number(1),
  },
}], { hidesPersons: true });

/** Each currency stands for itself. */
export const TASKS_ANSWER = answerOf(TASKS, {
  NetMinutes: number(120), Works: number(2), Cost: { gap: 'WithoutLabour', amounts: [{ currency: 'TRY', amount: 250 }, { currency: 'EUR', amount: 40 }] },
}, [
  {
    key: PUMP_CHECK.id, workOrderId: PUMP_CHECK.id, timeZone: ISTANBUL, of: {
      ...NIGHT_WORK, Number: text(PUMP_CHECK.number), Title: text(PUMP_CHECK.title), WorkType: kind(INSPECTION), Priority: { priority: 'High' },
      Status: { status: 'Closed' }, OpenedBy: text('Ada Yılmaz'), CreatedAt: { at: '2026-12-24T09:00:00Z' }, ClosedAt: { at: '2026-12-24T21:30:00Z' },
      NetMinutes: number(120), Cost: { amounts: [{ currency: 'TRY', amount: 250 }, { currency: 'EUR', amount: 40 }] }, Works: number(1),
    },
  },
  {
    key: DRIP.id, workOrderId: DRIP.id, timeZone: ISTANBUL, of: {
      Site: text(SITE.name), Number: text(DRIP.number), Title: text(DRIP.title), WorkType: kind(INSPECTION), Priority: { priority: 'Low' },
      Status: { status: 'Open' }, OpenedBy: text('Ada Yılmaz'), CreatedAt: { at: '2026-12-25T09:00:00Z' }, NetMinutes: NO_TIME, Cost: { gap: 'NoCost' },
      Works: number(1),
    },
  },
]);

const ANSWERS: Readonly<Record<string, (query: URLSearchParams | undefined) => OperationView>> = {
  [PRODUCTIVITY.id]: () => PRODUCTIVITY_ANSWER,
  [PERFORMANCE.id]: (query) => performanceAnswer(query?.get('byPerson') === 'true'),
  [WAITING_MAINTENANCE.id]: () => MAINTENANCE_ANSWER,
  [TASKS.id]: () => TASKS_ANSWER,
};

type OperationWork = components['schemas']['OperationWork'];

/** Work that a count opens. The second one hides who did it. */
export const COUNTED_WORKS: OperationWork[] = [PUMP_CHECK, DRIP].map(({ id, number: name, title, priority }, position) => ({
  id, number: name, title, priority, status: 'Closed', workType: { id: INSPECTION.id, key: INSPECTION.key, name: INSPECTION.name },
  facilityName: SITE.name, queueName: NIGHT.name, assigneeName: position === 0 ? CAN.name : null, timeZone: ISTANBUL, createdAt: '2026-12-24T09:00:00Z',
  dueAt: null, submittedAt: null, closedAt: '2026-12-24T21:30:00Z', cancelledAt: null, workMinutes: position === 0 ? 30 : null, hidesPerson: position === 1,
  actions: null,
}));

/** The works behind a count: as many as the count says, although one page shows fewer. */
function worksOf(id: string, query: URLSearchParams | undefined) {
  const answer = ANSWERS[id]?.(query);
  const row = query?.get('row');
  const cells = row ? answer?.rows.items.find(({ key }) => key === row)?.cells : answer?.totals;
  const total = cells?.[answer?.columns.findIndex((column) => column.id === query?.get('figure')) ?? -1]?.value ?? 0;
  return { items: COUNTED_WORKS.slice(0, total), total };
}

/** The question of the view, as the server gives it back. */
const asAsked = (query: URLSearchParams | undefined) => Object.fromEntries(
  ['from', 'fromTime', 'to', 'toTime'].flatMap((name) => {
    const value = query?.get(name);
    return value ? [[name, name.endsWith('Time') ? `${value}:00` : value]] : [];
  }),
);

/** The answers for the operation views. */
export function onOperationViews(api: FakeApi): FakeApi {
  api.on({ [`GET ${OPERATION_ROUTE}`]: () => VIEWS });
  for (const { id } of VIEWS.filter(({ obstacle }) => obstacle === null)) {
    api.on({
      [`GET ${OPERATION_ROUTE}/${id}`]: (_body, _path, query) => (
        { ...(ANSWERS[id]?.(query) ?? answerOf(VIEWS.find((one) => one.id === id) ?? TREND, {}, [])), ...asAsked(query) }
      ),
      [`GET ${OPERATION_ROUTE}/${id}/work-orders`]: (_body, _path, query) => worksOf(id, query),
    });
  }

  return api;
}

/** A server for one page of the operation views, with what its filters ask for. */
export const operationServer = (...rights: components['schemas']['Permission'][]) => onOperationViews(new FakeApi({
  'GET /me': account({ permissions: ['ViewReports' as const, ...rights].map((permission) => ({ permission, facilityIds: null })) }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
}));

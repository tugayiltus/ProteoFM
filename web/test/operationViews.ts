import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';

type OperationViewItem = components['schemas']['OperationViewItem'];
type OperationColumn = components['schemas']['OperationColumn'];
type ColumnId = components['schemas']['OperationColumnId'];
type ColumnKind = components['schemas']['OperationColumnKind'];

export const OPERATIONS = `/orgs/${NORTH.id}/reports/operations`;

const KINDS: Readonly<Partial<Record<ColumnId, ColumnKind>>> = {
  WorkType: 'WorkType', Priority: 'Priority', Status: 'Status', MaintenanceStatus: 'MaintenanceStatus', Day: 'Day', Week: 'Day', Periods: 'Number',
  Evidence: 'Number', WorksPerHour: 'Rate', Cost: 'Money',
};
const COUNTS: readonly ColumnId[] = [
  'Works', 'Opened', 'Completed', 'Cancelled', 'Open', 'OpenAtEnd', 'Late', 'Unassigned', 'WithoutTime', 'Samples', 'EstimateSamples', 'TargetSamples',
  'DeviationSamples',
];

/** A column as the server describes it. */
function column(id: ColumnId): OperationColumn {
  const written = id.endsWith('Minutes') ? 'Minutes' : id.endsWith('At') ? 'Time' : 'Text';
  const kind = COUNTS.includes(id) ? 'Works' : KINDS[id] ?? written;
  return { id, kind, opensWorks: kind === 'Works' };
}

const view = (id: string, reports: string[], columns: ColumnId[], more: Partial<OperationViewItem> = {}): OperationViewItem => ({
  id, reports, columns: columns.map(column), pivot: null, hasStatus: true, canSplitByPerson: false, obstacle: null, ...more,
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
], { hasStatus: false });
/** This person may not see what it stands on. */
export const POSTPONED = view('OP06', ['R09'], [
  'Number', 'Title', 'Site', 'WorkType', 'ChangedAt', 'PreviousDueAt', 'DueAt', 'MovedMinutes', 'Reason', 'Department', 'Team', 'Works',
], { obstacle: 'NoRight' });
export const TASKS = view('OP11', ['R01', 'R42'], [
  'Number', 'Title', 'Site', 'WorkType', 'Priority', 'Status', 'Department', 'Team', 'OpenedBy', 'CreatedAt', 'ClosedAt', 'NetMinutes', 'Cost', 'Works',
]);
export const VIEWS = [
  PRODUCTIVITY, SERVICE_JOBS, PERFORMANCE, TREND, WAITING_MAINTENANCE, POSTPONED,
  view('OP07', ['R02', 'R03', 'R04'], ['Department', 'Week', 'Works', 'Completed', 'Late']),
  view('OP08', ['R01', 'R03'], ['Site', 'Building', 'Floor', 'Area', 'Works', 'Open', 'Completed']),
  view('OP09', ['R01'], ['WorkType', 'Priority', 'Status', 'Works']),
  view('OP10', ['R03', 'R05'], ['Site', 'Department', 'Team', 'Works', 'Open', 'Unassigned', 'Late']),
  TASKS,
];

/** The answers for the operation views. */
export const onOperationViews = (api: FakeApi): FakeApi => api.on({ [`GET ${OPERATIONS}`]: () => VIEWS });

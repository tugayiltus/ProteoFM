import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';
import { OPERATIONS } from './teams';
import { CAN, JOB, workItem } from './workOrders';

type Schemas = components['schemas'];
type Work = Schemas['WorkOrderDetails'];
type Counts = Schemas['ColumnCounts'];

export const WORK_LIST = `GET /orgs/${NORTH.id}/work-orders`;
export const DISTRIBUTION = `GET /orgs/${NORTH.id}/reports/work-distribution`;

const NONE: Counts = { new: 0, read: 0, started: 0, paused: 0, finished: 0, cancelled: 0, postponed: 0, inReview: 0 };
/** The answer when nothing happened in the period. */
export const NO_WORK: Schemas['WorkDistribution'] = { total: 0, columns: NONE, rejected: 0, waitingForApproval: 0, people: [], departments: [] };

const SOME: Counts = { new: 2, read: 1, started: 1, paused: 1, finished: 3, cancelled: 1, postponed: 1, inReview: 2 };
/** A day with work in every column, some of it without a person and without a department. */
export const BUSY_DAY: Schemas['WorkDistribution'] = {
  total: 13, columns: { ...SOME, new: 3 }, rejected: 1, waitingForApproval: 4,
  people: [{ id: null, name: null, total: 1, columns: { ...NONE, new: 1 } }, { id: CAN.id, name: CAN.name, total: 12, columns: SOME }],
  departments: [
    { id: OPERATIONS.id, name: OPERATIONS.name, total: 12, columns: SOME }, { id: null, name: null, total: 1, columns: { ...NONE, new: 1 } },
  ],
};

const COLUMN_OF = {
  Open: 'New', Assigned: 'New', Viewed: 'Read', InProgress: 'Started', OnHold: 'Paused', PendingReview: 'InReview', Closed: 'Finished',
  Cancelled: 'Cancelled', Postponed: 'Postponed', Rejected: 'Rejected', PendingApproval: null,
} as const satisfies Record<Work['status'], Schemas['WorkColumn'] | null>;

/** A request that waits or was rejected is no work of a period. */
const isWork = ({ status }: Work) => status !== 'Rejected' && status !== 'PendingApproval';

export const HANDOVER_REQUEST: Schemas['SupportRequestItem'] = {
  id: '0199b3a0-0000-7000-8000-000000009301', kind: 'Handover', state: 'Waiting', personName: CAN.name, attempted: 'Changed the fuse.',
  need: 'Medium voltage', createdAt: '2026-12-24T12:00:00Z', decidedAt: null, decidedByName: null, decisionNote: null, toName: null,
};
export const REFUSED_SUPPORT: Schemas['SupportRequestItem'] = {
  ...HANDOVER_REQUEST, id: '0199b3a0-0000-7000-8000-000000009302', kind: 'Support', state: 'Refused', attempted: 'Called the supplier.',
  createdAt: '2026-12-23T12:00:00Z', decidedAt: '2026-12-23T13:00:00Z', decidedByName: 'Bora Kaya', decisionNote: 'Try the second pump first.',
};
/** The same request in the list of a planner. */
export const WAITING_SUPPORT: Schemas['WaitingSupportRequest'] = {
  id: HANDOVER_REQUEST.id, workOrderId: JOB.id, number: JOB.number, title: JOB.title, kind: HANDOVER_REQUEST.kind, personName: CAN.name, need: HANDOVER_REQUEST.need,
  createdAt: HANDOVER_REQUEST.createdAt,
};

function countsOf(work: Work[]): Counts {
  const inColumn = (column: Schemas['WorkColumn']) => work.filter(({ status }) => COLUMN_OF[status] === column).length;
  return {
    new: inColumn('New'), read: inColumn('Read'), started: inColumn('Started'), paused: inColumn('Paused'), finished: inColumn('Finished'),
    cancelled: inColumn('Cancelled'), postponed: inColumn('Postponed'), inReview: inColumn('InReview'),
  };
}

function sharesOf(work: Work[], ownerOf: (one: Work) => { id: string; name: string | null } | null): Schemas['WorkShare'][] {
  const owners = new Map(work.map((one) => [ownerOf(one)?.id ?? null, ownerOf(one)?.name ?? null]));
  return [...owners].map(([id, name]) => {
    const own = work.filter((one) => (ownerOf(one)?.id ?? null) === id);
    return { id, name, total: own.length, columns: countsOf(own) };
  });
}

/** Answers the list and the distribution from the same work with the same filters, like the server. */
export function onWorkBoard(api: FakeApi, all: () => Work[]): FakeApi {
  const found = (query: URLSearchParams | undefined) => {
    const [team, department, person] = ['teamId', 'departmentId', 'assigneeId'].map((name) => query?.get(name));
    return all().filter((one) => (!team || one.team?.id === team) && (!department || one.department?.id === department)
      && (!person || one.assignee?.id === person) && (query?.get('unassigned') !== 'true' || !one.assignee));
  };
  return api.on({
    [WORK_LIST]: (_body, _path, query) => {
      const column = query?.get('column');
      const items = found(query).filter((one) => {
        if (query?.get('measure') === 'WaitingForApproval') {
          return one.status === 'PendingApproval';
        }

        return column ? COLUMN_OF[one.status] === column : isWork(one);
      });
      return { items: items.map(workItem), total: items.length };
    },
    [DISTRIBUTION]: (_body, _path, query) => {
      const work = found(query);
      const counted = work.filter(isWork);
      const nobody = { id: null, name: null, total: 0, columns: NONE };
      const people = sharesOf(counted, ({ assignee }) => assignee);
      return {
        total: counted.length, columns: countsOf(counted), rejected: work.filter(({ status }) => status === 'Rejected').length,
        waitingForApproval: work.filter(({ status }) => status === 'PendingApproval').length,
        people: [people.find(({ id }) => id === null) ?? nobody, ...people.filter(({ id }) => id !== null)],
        departments: sharesOf(counted, ({ department }) => department),
      };
    },
    ...Object.fromEntries(all().map(({ id }) => [`${WORK_LIST}/${id}`, () => all().find((one) => one.id === id)])),
  });
}

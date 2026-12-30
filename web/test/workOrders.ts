import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { BUILDING, SITE } from './locations';
import { NORTH } from './people';
import { NIGHT } from './teams';
import { INSPECTION, WATER } from './workCatalog';

type WorkOrderItem = components['schemas']['WorkOrderItem'];
type WorkOrderDetails = components['schemas']['WorkOrderDetails'];
type WorkOrderHistoryItem = components['schemas']['WorkOrderHistoryItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

/** Work that a planner entered. The site is three hours ahead of UTC. */
export const PUMP_CHECK: WorkOrderDetails = {
  id: id('e201'), number: '2026-00021', isRequest: false, status: 'Open', facilityId: SITE.id, timeZone: 'Europe/Istanbul', locationId: BUILDING.id,
  place: [SITE.name, BUILDING.name], asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false }, category: null,
  workType: { id: INSPECTION.id, key: INSPECTION.key, name: INSPECTION.name }, priority: 'High', title: 'Check the pump',
  description: 'Measure the pressure.', dueAt: '2027-01-04T21:30:15Z', estimateMinutes: 45, remindAt: null, assignee: null, team: { id: NIGHT.id, name: NIGHT.name },
  department: null, createdByName: 'Ada Yılmaz', createdAt: '2026-12-24T09:00:00Z', decidedAt: null, requesterMessage: null, internalNote: null,
  cancelReason: null, holdReason: null, holdNote: null, solution: null, closureCode: null, submittedAt: null, reviewNote: null, postponedUntil: null, closedAt: null, sla: null,
  escalations: [], canEscalate: false, template: null, procedure: null, canBindProcedure: false,
  evidence: { requiresPhoto: false, requiresClosureCode: false, leastMinutes: null }, files: [], form: null, steps: [], canEdit: true, canCancel: true, canAssign: true,
  canPostpone: false, canClaim: false, canWork: false, canReview: false, isSample: false, isGuest: false, version: 4,
};
/** Work that came from a request and has ended. */
export const DRIP: WorkOrderDetails = {
  ...PUMP_CHECK, id: id('e202'), number: '2026-00012', isRequest: true, status: 'Cancelled', category: { id: WATER.id, name: WATER.name }, asset: null,
  title: 'Water on the floor', dueAt: null, estimateMinutes: null, team: null, createdByName: 'Bora Kaya', requesterMessage: 'We come today.',
  internalNote: 'Bring a mop.', cancelReason: 'The pipe was replaced.', files: [{ id: id('e2f1'), name: 'floor.jpg', size: 120_000, scanState: 'Clean' }],
  canEdit: false, canCancel: false, canAssign: false, version: 6,
};
export const workItem = (one: WorkOrderDetails): WorkOrderItem => ({
  id: one.id, number: one.number, isRequest: one.isRequest, status: one.status, priority: one.priority, title: one.title, place: one.place,
  asset: one.asset, assigneeName: one.assignee?.name ?? null, queueName: one.team?.name ?? one.department?.name ?? null, dueAt: one.dueAt,
  timeZone: one.timeZone, createdAt: one.createdAt, facilityId: one.facilityId, workType: one.workType, createdByName: one.createdByName,
  estimateMinutes: one.estimateMinutes, source: null, remainingMinutes: one.dueAt && !['Closed', 'Rejected', 'Cancelled'].includes(one.status) ? 1500 : null,
  isSample: one.isSample, version: one.version,
});

export const WORK_HISTORY: WorkOrderHistoryItem[] = [
  { id: id('e2a3'), action: 'work_order.assigned', actorName: 'Bora Kaya', occurredAt: '2026-12-24T11:00:00Z', fromName: 'Can Demir', toName: 'Ece Arslan' },
  { id: id('e2a2'), action: 'work_order.updated', actorName: 'Bora Kaya', occurredAt: '2026-12-24T10:00:00Z', fromName: null, toName: null },
  { id: id('e2a1'), action: 'work_order.created', actorName: null, occurredAt: '2026-12-24T09:00:00Z', fromName: null, toName: null },
];

/** A technician of the site. */
export const CAN = { id: id('e301'), name: 'Can Demir', isActive: true };
export const ECE = { id: id('e302'), name: 'Ece Arslan', isActive: true };

type TimeEntryItem = components['schemas']['TimeEntryItem'];

/** Work of the signed-in technician, with a target and proofs that its category asks for. */
export const JOB: WorkOrderDetails = {
  ...PUMP_CHECK, id: id('e203'), number: '2026-00022', status: 'InProgress', title: 'Replace the filter', category: { id: WATER.id, name: WATER.name },
  assignee: { id: id('00a1'), name: 'Ada Yılmaz', isActive: true }, team: null,
  sla: {
    startedAt: '2026-12-24T09:00:00Z', responseDueAt: '2026-12-24T10:00:00Z', respondedAt: '2026-12-24T10:30:00Z',
    resolutionDueAt: '2027-01-04T21:30:00Z', pausedAt: null, endedAt: null, isResponseLate: true, isResolutionLate: false,
  },
  evidence: { requiresPhoto: true, requiresClosureCode: true, leastMinutes: 30 },
  canEdit: false, canCancel: false, canAssign: false, canWork: true, version: 7,
};
export const MEASURED: TimeEntryItem = {
  id: id('e2b1'), kind: 'Timer', activity: 'Work', cost: null, personName: 'Ada Yılmaz', startedAt: '2026-12-24T10:30:00Z', endedAt: '2026-12-24T10:55:00Z', minutes: 25, note: null,
};
export const RUNNING: TimeEntryItem = {
  id: id('e2b2'), kind: 'Timer', activity: 'Work', cost: null, personName: 'Ada Yılmaz', startedAt: '2026-12-24T11:00:00Z', endedAt: null, minutes: null, note: null,
};
export const BY_HAND: TimeEntryItem = {
  id: id('e2b3'), kind: 'Manual', activity: 'Preparation', cost: null, personName: 'Ada Yılmaz', startedAt: '2026-12-24T08:00:00Z', endedAt: '2026-12-24T08:20:00Z', minutes: 20,
  note: 'Fetched the filter',
};

type CommentItem = components['schemas']['CommentItem'];
type RecurrenceState = components['schemas']['RecurrenceState'];

/** The latest first, as the server sends them. One was written by somebody who has left. */
export const COMMENTS: CommentItem[] = [
  { id: id('e2c2'), authorName: 'Can Demir', text: 'The filter is here.\nI bring it at noon.', mentions: ['Ece Arslan'], createdAt: '2026-12-24T12:00:00Z' },
  { id: id('e2c1'), authorName: null, text: 'The door is locked.', mentions: [], createdAt: '2026-12-24T11:30:00Z' },
];

/** Work that ran late and that a person escalated after that. */
export const LATE: Pick<WorkOrderDetails, 'escalations' | 'canEscalate'> = {
  escalations: [
    { id: id('e2d1'), level: 1, reason: null, actorName: null, createdAt: '2026-12-24T10:15:00Z' },
    { id: id('e2d2'), level: null, reason: 'The part is missing.', actorName: 'Can Demir', createdAt: '2026-12-24T11:00:00Z' },
  ],
  canEscalate: true,
};

/** Work that no rule repeats. */
export const ONCE: RecurrenceState = { sourceId: JOB.id, version: 0, rule: null, nextAt: null, latestId: JOB.id, outcome: null };

/** Every two weeks at half past eight at the site. A later piece of work exists already. */
export const FORTNIGHTLY: RecurrenceState = {
  sourceId: JOB.id, version: 3, rule: { mode: 'Calendar', unit: 'Week', every: 2, localMinute: 510, endsOn: '2027-06-30' },
  nextAt: '2027-01-18T05:30:00Z', latestId: id('e204'), outcome: null,
};

/** Work that needs no other work. */
const alone = (path: string): components['schemas']['WorkLinks'] => ({
  workOrderId: path.slice(path.lastIndexOf('/') + 1), version: 1, main: null, dependents: [], canAdd: false, canLink: false,
});

/** What the page of a work order asks for beside the work, its times and its files. */
export const sideRoutes = (path: string) => ({
  [`GET ${path}/comments`]: () => ({ items: COMMENTS, total: COMMENTS.length }),
  [`GET ${path}/recurrence`]: () => ONCE,
  [`GET ${path}/dependents`]: () => alone(path),
  [`GET ${path}/parts`]: () => ({ parts: [], reservations: [], canPlan: false }),
  [`GET ${path.slice(0, path.indexOf('/work-orders'))}/findings`]: () => ({ items: [], total: 0 }),
  [`GET ${path.slice(0, path.indexOf('/work-orders'))}/compliance-documents`]: () => ({ items: [], total: 0 }),
  [`GET /orgs/${NORTH.id}/inspections`]: () => ({ items: [], total: 0 }),
  [`GET /orgs/${NORTH.id}/costs`]: () => ({ items: [], total: 0, isWithoutLabour: false }),
  [`GET /orgs/${NORTH.id}/costs/summary`]: () => ({ totals: [], uncountedMinutes: 0, unpricedMovements: 0, isWithoutLabour: false }),
});

import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { SITE } from './locations';
import { BORA } from './members';
import { NIGHT } from './teams';
import { CLEANING, INSPECTION } from './workCatalog';
import { CAN, DRIP, PUMP_CHECK, workItem } from './workOrders';

type ActivityItem = components['schemas']['ActivityItem'];
type Dashboard = components['schemas']['Dashboard'];
type WorkOrderReport = components['schemas']['WorkOrderReport'];
type WorkOrderReportRow = components['schemas']['WorkOrderReportRow'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const typeOf = ({ id: type, key, name }: typeof INSPECTION) => ({ id: type, key, name });
const AS_OF = '2027-01-04T09:30:00Z';

export const ACTIVITIES: ActivityItem[] = [
  {
    id: id('f101'), action: 'work_order.assigned', subject: 'WorkOrder', subjectId: PUMP_CHECK.id, label: PUMP_CHECK.number, title: PUMP_CHECK.title,
    facilityId: SITE.id, timeZone: 'Europe/Istanbul', actorName: BORA.displayName, occurredAt: '2027-01-03T21:30:00Z', isSample: false,
  },
  {
    id: id('f102'), action: 'asset.status_changed', subject: 'Asset', subjectId: BOOSTER.id, label: BOOSTER.code, title: BOOSTER.name,
    facilityId: SITE.id, timeZone: 'Europe/Istanbul', actorName: null, occurredAt: '2027-01-03T08:00:00Z', isSample: false,
  },
];

export const SUMMARY: components['schemas']['WorkOrderSummary'] = {
  open: 1240, unassigned: 3, overdue: 2, dueToday: 6, waitingForApproval: 4, completed: 9, cancelled: 0, asOf: AS_OF,
};
export const DASHBOARD: Dashboard = {
  summary: SUMMARY,
  dueToday: [workItem(PUMP_CHECK)],
  openByWorkType: [{ workType: typeOf(INSPECTION), count: 7 }, { workType: typeOf(CLEANING), count: 2 }],
  criticalAssets: { total: 5, notRunning: 1, assets: [{ id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, operatingStatus: 'Faulty' }] },
  repairTime: { averageHours: 3.5, count: 2 },
  activities: ACTIVITIES,
  shortcuts: ['TodaysWork', 'AllWork', 'NewWorkOrder', 'Approvals', 'NewRequest', 'InviteMember', 'Reports', 'Activity', 'ScanLabel'],
};

export const OVERVIEW: components['schemas']['WorkOverview'] = {
  today: { new: 3, read: 1, started: 2, completed: 4 },
  allTime: { new: 1200, read: 8, started: 32, completed: 5000 },
  period: { new: 5, read: 2, started: 6, completed: 7 },
  departments: [{ id: id('f201'), name: 'Technical services', stages: { new: 2, read: 0, started: 1, completed: 3 } }],
  groups: [
    { group: 'AssignedToMe', open: 5 }, { group: 'MyTeams', open: 11 }, { group: 'MyDepartments', open: 12 }, { group: 'MyRequests', open: 1 },
    { group: 'CreatedByMe', open: 0 }, { group: 'AllMine', open: 21 },
  ],
  types: [{ workType: typeOf(INSPECTION), waiting: 6, completed: 13 }],
  completedSince: '2026-12-29',
  highPriority: 14,
  veryHighPriority: 15,
  waitingForApproval: 16,
  repairTarget: { actualHours: 2.5, targetHours: 4, count: 8, state: 'Reached' },
  criticalAssets: [
    { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, operatingStatus: 'Faulty', lastFaultAt: '2027-01-03T08:00:00Z', warning: 'Alert' },
    { id: id('f301'), code: 'GEN-1', name: 'Generator', operatingStatus: 'Running', lastFaultAt: null, warning: 'None' },
  ],
};

/** What somebody gets who only asks for work in the portal. */
export const PORTAL_DASHBOARD: Dashboard = {
  summary: null, dueToday: [], openByWorkType: [], criticalAssets: null, repairTime: null, activities: [], shortcuts: ['NewRequest'],
};

const row = (one: typeof PUMP_CHECK, more: Partial<WorkOrderReportRow> = {}): WorkOrderReportRow => ({
  id: one.id, number: one.number, status: one.status, priority: one.priority, workType: typeOf(INSPECTION), title: one.title, facilityName: SITE.name,
  queueName: NIGHT.name, assigneeName: null, timeZone: one.timeZone, createdAt: '2027-01-02T21:30:00Z', dueAt: one.dueAt, submittedAt: null,
  closedAt: null, cancelledAt: null, workMinutes: 0, ...more,
});

export const REPORT: WorkOrderReport = {
  asOf: AS_OF,
  totals: {
    total: 12, open: 7, overdue: 2, completed: 4, cancelled: 1, workMinutes: 750,
    sla: { responseMet: 3, responseEligible: 4, resolutionMet: 0, resolutionEligible: 0 },
    repairTime: { averageHours: null, count: 0 },
  },
  byTeam: [{ id: NIGHT.id, name: NIGHT.name, total: 8, overdue: 2, completed: 3 }, { id: null, name: null, total: 4, overdue: 0, completed: 1 }],
  byPerson: [{ id: CAN.id, name: CAN.name, total: 5, overdue: 1, completed: 4 }, { id: null, name: null, total: 7, overdue: 1, completed: 0 }],
  rows: { items: [row(PUMP_CHECK), row(DRIP, { queueName: null, assigneeName: CAN.name, workMinutes: 90 })], total: 2 },
};

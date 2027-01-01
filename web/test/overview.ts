import type { components } from '../src/api/schema';

const NOTHING = { new: 0, read: 0, started: 0, completed: 0 };

/** The daily view of somebody without any work. */
export const EMPTY_OVERVIEW: components['schemas']['WorkOverview'] = {
  today: NOTHING, allTime: NOTHING, period: NOTHING, departments: [], groups: [], types: [], completedSince: '2026-12-29', highPriority: 0,
  veryHighPriority: 0, waitingForApproval: null, repairTarget: null, criticalAssets: [],
};

/** The figures above the list of work when there is no work. */
export const NO_FIGURES: components['schemas']['WorkOrderSummary'] = {
  open: 0, unassigned: 0, overdue: 0, dueToday: 0, waitingForApproval: null, completed: 0, cancelled: 0, asOf: '2027-01-04T08:00:00Z',
};

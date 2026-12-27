import type { components } from '../src/api/schema';

const NOTHING = { new: 0, read: 0, started: 0, completed: 0 };

/** The daily view of somebody without any work. */
export const EMPTY_OVERVIEW: components['schemas']['WorkOverview'] = {
  today: NOTHING, allTime: NOTHING, period: NOTHING, departments: [], groups: [], types: [], completedSince: '2026-12-29', highPriority: 0,
  veryHighPriority: 0, waitingForApproval: null, repairTarget: null, criticalAssets: [],
};

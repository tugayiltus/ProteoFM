import type { components } from '../src/api/schema';
import { NIGHT, OFFICE_1 } from './calendars';
import { SITE } from './locations';

type PolicyItem = components['schemas']['PolicyItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const EVERYWHERE: PolicyItem = {
  id: id('f1'), facilityId: null, number: 1, calendarSeriesId: OFFICE_1.seriesId,
  targets: [{ priority: 'Low', responseMinutes: null, resolutionMinutes: 2400 }, { priority: 'High', responseMinutes: 30, resolutionMinutes: 240 }],
  pausingReasons: ['Parts', 'Approval'], publishedAt: '2026-06-01T08:00:00Z', version: 2,
};
export const AT_SITE: PolicyItem = {
  id: id('f2'), facilityId: SITE.id, number: 1, calendarSeriesId: OFFICE_1.seriesId,
  targets: [{ priority: 'High', responseMinutes: 15, resolutionMinutes: 120 }], pausingReasons: [], publishedAt: null, version: 3,
};
export const POLICIES = [EVERYWHERE, AT_SITE];
/** Its calendar has only a draft, so nobody can choose it. */
export const UNPUBLISHED_CALENDAR = NIGHT;

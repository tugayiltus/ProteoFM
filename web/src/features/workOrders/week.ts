import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import type { FirstDay } from '../../shell/usePreferences';
import { useOrgId } from '../assets/assets';
import { addDays, firstOfWeek } from '../maintenance/days';
import { recordsOf, savedParameters, type WorkFilter } from './workFilter';
import { WORK_ORDERS_ADDRESS, workOrderRoot } from './workOrders';

export type WorkDay = components['schemas']['WorkDay'];

const DAYS_OF_WEEK = 7;

/** The first day of the strip: the start of the week in which the chosen day lies, or else today. */
export const startOfStrip = (chosen: string | null, today: string, first: FirstDay) => firstOfWeek(chosen ?? today, first);

/** The same strip some weeks later or earlier. */
export const weeksAway = (start: string, count: number) => addDays(start, count * DAYS_OF_WEEK);

/** The part of the filter that the strip counts with. Work without a person is no group, and a state or a stage says nothing about a day. */
export const weekQuery = (filter: WorkFilter) => ({
  ...(filter.shown && filter.shown !== 'Unassigned' && { group: filter.shown }),
  ...recordsOf(filter),
});

/** The list with exactly the work that a number of the strip counts. */
export const dayAddress = (filter: WorkFilter, day: string, measure: 'Due' | 'Completed') => (
  `${WORK_ORDERS_ADDRESS}?${new URLSearchParams({ ...savedParameters({ ...weekQuery(filter), measure, from: day, to: day }), week: day })}`
);

export function useWorkWeek(from: string, filter: WorkFilter) {
  const orgId = useOrgId();
  const query = { from, ...weekQuery(filter) };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'week', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/week', { params: { path: { orgId }, query }, signal })),
  });
}

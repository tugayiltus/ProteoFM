import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { workOrderRoot, type WorkOrderStatus } from './workOrders';

export type RecurrenceState = components['schemas']['RecurrenceState'];
export type RecurrenceRule = components['schemas']['RecurrenceRule'];

export const RECURRENCE_MODES = ['Calendar', 'Closing'] as const satisfies readonly RecurrenceRule['mode'][];
export const RECURRENCE_UNITS = ['Day', 'Week', 'Month'] as const satisfies readonly RecurrenceRule['unit'][];

/** The server sets no rule on work that never began or was given up. */
const WITHOUT_RULE: readonly WorkOrderStatus[] = ['PendingApproval', 'Rejected', 'Cancelled'];
export const canRecur = (status: WorkOrderStatus) => !WITHOUT_RULE.includes(status);

const MINUTES_OF_HOUR = 60;
const TIME = /^(\d{2}):(\d{2})/;

/** The minute of the day for a time such as `08:30`, or null for a text that is no time. */
export function minuteOf(time: string): number | null {
  const [, hours, minutes] = TIME.exec(time) ?? [];
  return hours === undefined || minutes === undefined ? null : Number(hours) * MINUTES_OF_HOUR + Number(minutes);
}

/** The time of the day as `HH:mm`. */
export const timeOf = (minute: number) => (
  [Math.floor(minute / MINUTES_OF_HOUR), minute % MINUTES_OF_HOUR].map((part) => String(part).padStart(2, '0')).join(':')
);

export const readRecurrence = (orgId: string, id: string) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/recurrence', { params: { path: { orgId, id } } }))
);

/** The rule by which the work is made again. Every piece of work that the rule made shows the same one. */
export function useRecurrence(id: string) {
  const orgId = useOrgId();
  return useQuery({ queryKey: [...workOrderRoot(orgId), 'recurrence', id], queryFn: () => readRecurrence(orgId, id) });
}

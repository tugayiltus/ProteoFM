import { ApiError } from '../../api/client';
import type { components } from '../../api/schema';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { periodAddress, periodOf, withDay } from '../reports/period';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { minuteOf } from '../workOrders/repetition';
import { WORK_STATUSES } from '../workOrders/workOrders';
import type { OperationFilterField, OperationViewItem } from './operationViews';

type WorkOrderStatus = components['schemas']['WorkOrderStatus'];
export type Address = ReturnType<typeof useAddressFilter>;

/** What was refused never became work, so no view counts it. */
export const OPERATION_STATUSES = WORK_STATUSES.filter((status) => status !== 'Rejected');

/** The hours of a day on the clock of the site. */
export const HOURS: readonly number[] = Array.from({ length: 24 }, (_, hour) => hour);
const hourOf = (written: string | null) => HOURS.find((hour) => String(hour) === written) ?? null;

/** Reads the question of an address. What the view does not take is left out, because the server would refuse it. */
export function questionOf({ text, id }: Pick<Address, 'text' | 'id'>, view: Pick<OperationViewItem, 'filters' | 'canSplitByPerson'>) {
  const ifTaken = <Value>(field: OperationFilterField, value: Value) => (view.filters.includes(field) ? value : null);
  const { from, to } = periodOf(text);
  // A time says nothing without its day.
  const time = (name: string, day: string | null) => {
    const written = text(name);
    return day && written && minuteOf(written) !== null ? written : null;
  };
  return {
    from,
    fromTime: time('fromTime', from),
    to,
    toTime: time('toTime', to),
    facilityId: id('site'),
    workTypeId: ifTaken('WorkType', id('type')),
    status: ifTaken('Status', oneOf<WorkOrderStatus>(OPERATION_STATUSES, text('status'))),
    priority: ifTaken('Priority', oneOf(PRIORITIES, text('priority'))),
    departmentId: ifTaken('Department', id('department')),
    teamId: ifTaken('Team', id('team')),
    assigneeId: ifTaken('Assignee', id('person')),
    // A shift belongs to a site, so it says nothing without one.
    shiftId: ifTaken('Shift', id('site') && id('shift')),
    hour: ifTaken('Hour', hourOf(text('hour'))),
    // Nobody sees people split up without asking for it.
    byPerson: view.canSplitByPerson && text('byPerson') === 'true' ? true : null,
  };
}
export type OperationQuestion = ReturnType<typeof questionOf>;

/** The question as the server asks for it. Midnight is the hour zero, so only what is missing is left out. */
export const questionQuery = (question: OperationQuestion) => (
  Object.fromEntries(Object.entries(question).filter(([, value]) => value !== null)) as Partial<{ [Name in keyof OperationQuestion]: NonNullable<OperationQuestion[Name]> }>
);

/** Another first or last day. A time goes together with its day. */
export function dayChange({ from, to, fromTime, toTime }: OperationQuestion, name: 'from' | 'to', day: string | null) {
  const next = withDay({ today: false, from, to }, name, day);
  return { ...periodAddress(next), fromTime: next.from && fromTime, toTime: next.to && toTime };
}

/** Why the server refused each part of a filter. */
export const refusalsOf = (error: unknown) => (error instanceof ApiError && error.code === 'validation.failed' ? error.fields : {});

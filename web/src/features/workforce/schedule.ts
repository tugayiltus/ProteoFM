import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { explained } from '../../shell/explained';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import type { FirstDay } from '../../shell/usePreferences';
import { clockTime, onlyInstantOf, startOfDay } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { addDays, addMonths, firstOfMonth, firstOfWeek, weeksOfMonth } from '../maintenance/days';
import { todayIn } from '../maintenance/maintenance';
import { workforceRoot } from './workforce';

type Schemas = components['schemas'];
export type Capacity = Schemas['Capacity'];
export type PersonCapacity = Schemas['PersonCapacity'];
export type CapacityBooking = Schemas['CapacityBooking'];
export type CapacityWork = Schemas['CapacityWork'];
export type WorkedTime = Schemas['WorkedTime'];
export type ShiftLoad = Schemas['ShiftLoad'];
export type PoolItem = Schemas['PoolItem'];
export type PoolKind = Schemas['PoolKind'];
export type BookingQuestion = Schemas['BookingQuestion'];
export type DispatchPlan = Schemas['DispatchPlan'];
export type BulkResult = Schemas['BulkResult'];

export const POOL_KINDS = ['Unassigned', 'Unscheduled'] as const satisfies readonly PoolKind[];

const MINUTE_MS = 60_000;
const QUARTER_MS = 15 * MINUTE_MS;
const HOUR_MS = 60 * MINUTE_MS;
/** What a day without a shift shows. */
const USUAL_HOURS = { from: 8, to: 18 };
/** The usual start of work, for a day on which the person has no shift. */
const USUAL_START = '08:00';

export interface ScheduleFilter {
  site: string;
  team: string | null;
  department: string | null;
}

const queryOf = ({ site, team, department }: ScheduleFilter) => ({
  facilityId: site, ...(team && { teamId: team }), ...(department && { departmentId: department }),
});

/** The shifts, absences and booked times of one page of people. */
export function useCapacity(filter: ScheduleFilter & { person: string | null }, search: string, from: string, days: number, page: number) {
  const orgId = useOrgId();
  const query = {
    ...queryOf(filter), ...(filter.person && { memberId: filter.person }), ...(search.trim() && { search: search.trim() }), from, days, page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'capacity', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-schedule/capacity', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Work that waits for a person or for a time. */
export function usePool(filter: ScheduleFilter, kind: PoolKind, workType: string | null, search: string, page: number) {
  const orgId = useOrgId();
  const query = {
    ...queryOf(filter), kind, ...(workType && { workTypeId: workType }), ...(search.trim() && { search: search.trim() }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'pool', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-schedule/pool', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Every department, for a filter. */
export function useAllDepartments(isAllowed: boolean) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'departments', 'all'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query }, signal }))
    )),
    enabled: isAllowed,
  });
}

/** What a time would do to the shifts that it leaves and reaches. Nothing changes. */
export function useBookingPreview(question: BookingQuestion | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'preview', question],
    queryFn: ({ signal }) => (
      question && unwrap(api.POST('/api/v1/orgs/{orgId}/bookings/preview', { params: { path: { orgId } }, body: question, signal }))
    ),
    enabled: question !== null,
    gcTime: 0,
  });
}

/** Who the assistant proposes for each piece of work. Nothing changes. */
export function useDispatchPlan(site: string, workOrderIds: string[]) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'dispatch', site, workOrderIds],
    queryFn: ({ signal }) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/dispatch/preview', { params: { path: { orgId } }, body: { facilityId: site, workOrderIds }, signal }))
    ),
    gcTime: 0,
    // A proposal that changes under the hand of the person is not the one that they accept.
    staleTime: Infinity,
  });
}

/** How often work was handed over from one shift to another, the latest first. */
export function useHandovers(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workforceRoot(orgId), 'handovers', workOrderId],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/handovers', { params: { path: { orgId, id: workOrderId } }, signal }))
    ),
  });
}

export const minutesBetween = (startsAt: string, endsAt: string) => Math.round((Date.parse(endsAt) - Date.parse(startsAt)) / MINUTE_MS);

const isIn = (instant: string, { startsAt, endsAt }: Pick<ShiftLoad, 'startsAt' | 'endsAt'>) => (
  Date.parse(startsAt) <= Date.parse(instant) && Date.parse(instant) < Date.parse(endsAt)
);

/** Where somebody has put a booking that is not confirmed yet. */
export interface Placed { id: string; membershipId: string; startsAt: string; endsAt: string }

/**
 * The people with one booking at its new place. Only the picture changes: without a place every booking stands where the server
 * has it, so a move that failed goes back by itself.
 */
export function placeBooking(people: PersonCapacity[], placed: Placed | null, timeZone: string): PersonCapacity[] {
  const booking = people.flatMap(({ bookings }) => bookings).find(({ id }) => id === placed?.id);
  if (!placed || !booking) {
    return people;
  }

  const { startsAt, endsAt } = placed;
  return people.map((person) => {
    const others = person.bookings.filter(({ id }) => id !== placed.id);
    if (person.id !== placed.membershipId) {
      return { ...person, bookings: others };
    }

    const shift = person.shifts.find((one) => isIn(startsAt, one));
    // Without a shift the day of the clock counts.
    const shiftOn = shift?.on ?? clockTime(startsAt, timeZone).slice(0, 'YYYY-MM-DD'.length);
    return { ...person, bookings: [...others, { ...booking, startsAt, endsAt, shiftOn, shiftId: shift?.shiftId ?? booking.shiftId }] };
  });
}

/** The day of the clock on which somebody began to work. */
const startsOn = ({ startedAt }: WorkedTime, day: string, timeZone: string) => clockTime(startedAt, timeZone).startsWith(day);

/** What a person really did on a day, the earliest first. */
export const workedOn = ({ worked }: Pick<PersonCapacity, 'worked'>, day: string, timeZone: string) => (
  worked.filter((time) => startsOn(time, day, timeZone)).sort((one, other) => Date.parse(one.startedAt) - Date.parse(other.startedAt))
);

/** Whether the time began in the hour. */
export const startsIn = (hour: string, { startedAt }: Pick<WorkedTime, 'startedAt'>) => (
  Date.parse(hour) <= Date.parse(startedAt) && Date.parse(startedAt) < Date.parse(hour) + HOUR_MS
);

/** The hours that a day shows, each as the instant at which it starts. A shift that goes on after midnight stays whole. */
export function hoursOf(people: readonly PersonCapacity[], day: string, timeZone: string): string[] {
  const start = Date.parse(startOfDay(day, timeZone));
  const spans = people.flatMap(({ shifts, bookings, worked }) => [
    ...shifts.filter(({ on }) => on === day), ...bookings.filter(({ shiftOn }) => shiftOn === day),
    // The hour in which somebody began to work stands on the board, also outside of the shifts.
    ...workedOn({ worked }, day, timeZone).map(({ startedAt }) => ({ startsAt: startedAt, endsAt: new Date(Date.parse(startedAt) + MINUTE_MS).toISOString() })),
  ]);
  const [from, to] = spans.length > 0
    ? [Math.min(...spans.map(({ startsAt }) => Date.parse(startsAt))), Math.max(...spans.map(({ endsAt }) => Date.parse(endsAt)))]
    : [start + USUAL_HOURS.from * HOUR_MS, start + USUAL_HOURS.to * HOUR_MS];
  const first = Math.floor((from - start) / HOUR_MS);
  const end = Math.ceil((to - start) / HOUR_MS);
  return Array.from({ length: end - first }, (_, index) => new Date(start + (first + index) * HOUR_MS).toISOString());
}

/** What of a booked time an hour shows: its start, that it goes on, or nothing. */
export function partIn(hour: string, { startsAt, endsAt }: Pick<CapacityBooking, 'startsAt' | 'endsAt'>): 'start' | 'rest' | null {
  const from = Date.parse(hour);
  const [start, end] = [Date.parse(startsAt), Date.parse(endsAt)];
  if (start >= from && start < from + HOUR_MS) {
    return 'start';
  }

  return start < from && end > from ? 'rest' : null;
}

/** A time on the clocks of the site. In autumn the clocks show one hour twice, so the instant is kept with it where it is known. */
export interface Start { startsAt: string; instant: string | null }

export const startAt = (instant: string, timeZone: string): Start => ({ startsAt: clockTime(instant, timeZone), instant });

/** The instant of an entered time. A time that nobody changed stays the instant that it was. */
export const instantFor = (clock: string, known: Start | null, timeZone: string): string | null => (
  known?.instant && known.startsAt === clock ? known.instant : onlyInstantOf(clock, timeZone)
);

/** The time that a booking gets on another day: the same time of the day. After midnight it stays in the night of its shift. */
export function sameTimeOn(day: string, { startsAt, shiftOn }: Pick<CapacityBooking, 'startsAt' | 'shiftOn'>, timeZone: string): Start {
  const present = startAt(startsAt, timeZone);
  const [clockDay = '', time = ''] = present.startsAt.split('T');
  const next = `${clockDay > shiftOn ? addDays(day, 1) : day}T${time}`;
  return next === present.startsAt ? present : { startsAt: next, instant: null };
}

/** The next full quarter of an hour. */
const nextQuarter = () => new Date(Math.ceil(Date.now() / QUARTER_MS) * QUARTER_MS).toISOString();

/** The first time that is offered for new work on a day: the start of the shift of that day, or soon when that has passed today. */
export function firstTimeOn(day: string, person: Pick<PersonCapacity, 'shifts'> | undefined, timeZone: string): Start {
  const shift = person?.shifts.find(({ on }) => on === day);
  const usual: Start = shift ? startAt(shift.startsAt, timeZone) : { startsAt: `${day}T${USUAL_START}`, instant: null };
  const soon = startAt(nextQuarter(), timeZone);
  return soon.startsAt.startsWith(day) && soon.startsAt > usual.startsAt ? soon : usual;
}

/** A start that the server refuses has passed or is too far away. */
export const explainStart = <T>(send: () => Promise<T>) => explained(['startsAt'], 'booking_time', send);

/** The day that it is now at the site. It stays the same while the page is open. */
export const useToday = (timeZone: string) => useMemo(() => todayIn(timeZone), [timeZone]);

export const overlaps = (one: { startsAt: string; endsAt: string }, other: { startsAt: string; endsAt: string }) => (
  Date.parse(one.startsAt) < Date.parse(other.endsAt) && Date.parse(other.startsAt) < Date.parse(one.endsAt)
);

/** Whether a person can take work in an hour. */
export function stateIn(hour: string, { shifts, absences }: Pick<PersonCapacity, 'shifts' | 'absences'>): 'away' | 'free' | 'outside' {
  const span = { startsAt: hour, endsAt: new Date(Date.parse(hour) + HOUR_MS).toISOString() };
  if (absences.some((absence) => overlaps(absence, span))) {
    return 'away';
  }

  return shifts.some((shift) => overlaps(shift, span)) ? 'free' : 'outside';
}

export const SCHEDULE_VIEWS = ['day', 'week', 'month'] as const;
export type ScheduleView = (typeof SCHEDULE_VIEWS)[number];
const WEEK = 7;

/** The days of a view: one day, a week from its first day, or all weeks of a month. */
export function daysOf(view: ScheduleView, day: string, first: FirstDay): { from: string; to: string; days: number } {
  if (view === 'day') {
    return { from: day, to: day, days: 1 };
  }

  const from = firstOfWeek(view === 'week' ? day : firstOfMonth(day), first);
  const days = view === 'week' ? WEEK : weeksOfMonth(day, first).length * WEEK;
  return { from, to: addDays(from, days - 1), days };
}

export function stepFrom(view: ScheduleView, day: string, count: number): string {
  return view === 'month' ? addMonths(day, count) : addDays(day, view === 'week' ? count * WEEK : count);
}

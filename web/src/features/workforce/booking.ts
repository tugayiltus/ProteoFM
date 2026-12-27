import { isClockTime } from '../../shell/zonedTime';
import { instantFor, minutesBetween, type BookingQuestion, type CapacityBooking, type CapacityWork, type Placed, type Start } from './schedule';

const MINUTE_MS = 60_000;

/** What every booking says: who, when and how long. The texts of a form. */
export interface BookingValues { membershipId: string; startsAt: string; minutes: string }
export type BookingField = keyof BookingValues;

/** A person and a time on the clocks of the site. */
export type Target = Pick<BookingValues, 'membershipId'> & Start;

/** A booking whose work the planner can see. Only such a one can be changed. */
export type OpenBooking = CapacityBooking & { work: CapacityWork };

export const isOpen = (booking: CapacityBooking): booking is OpenBooking => booking.work !== null;

/** No length means the estimate of the work, or for a booking the length that it has. */
export const minutesOf = (text: string) => (text === '' ? null : Number(text));

/** The question that the server answers with the load before and after, or null while something is missing. */
export function questionOf(
  workOrderId: string, { membershipId, startsAt, minutes }: BookingValues, offered: Start, timeZone: string,
): BookingQuestion | null {
  const instant = isClockTime(startsAt) ? instantFor(startsAt, offered, timeZone) : null;
  return membershipId && instant ? { workOrderId, membershipId, startsAt: instant, minutes: minutesOf(minutes) } : null;
}

export const endOf = (startsAt: string, minutes: number) => new Date(Date.parse(startsAt) + minutes * MINUTE_MS).toISOString();

export type EntryError = object | null;

/** Where a booking stands while a person decides about its new time. A time that the clocks do not have leaves it where it is. */
export function placedAt({ id, startsAt, endsAt }: CapacityBooking, target: Target, timeZone: string): Placed | null {
  const instant = instantFor(target.startsAt, target, timeZone);
  return instant ? { id, membershipId: target.membershipId, startsAt: instant, endsAt: endOf(instant, minutesBetween(startsAt, endsAt)) } : null;
}

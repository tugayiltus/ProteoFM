import type { DateTimeInputProps } from '@astryxdesign/core/DateTimeInput';

type ClockTime = NonNullable<DateTimeInputProps['value']>;

/** Whether a text of a form is a date with a time, as the input for both wants it. */
export const isClockTime = (text: string): text is ClockTime => /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(text);

/** The date and the time that a clock in the time zone shows, `YYYY-MM-DDTHH:mm`. */
export function clockTime(instant: string | number, timeZone: string): string {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
  }).formatToParts(new Date(instant));
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((one) => one.type === type)?.value ?? '';
  return `${part('year')}-${part('month')}-${part('day')}T${part('hour')}:${part('minute')}`;
}

/** The instant at which a clock in the time zone shows this date and time. */
export function instantOf(clock: string, timeZone: string): string {
  const asUtc = Date.parse(`${clock}Z`);
  const shift = (at: number) => Date.parse(`${clockTime(at, timeZone)}Z`) - at;
  // The first result can lie on the other side of a clock change, so the shift is read again there.
  const near = asUtc - shift(asUtc);
  return new Date(asUtc - shift(near)).toISOString();
}

/** The instant at which a calendar day starts in the time zone. Later days are counted with `add`. */
export function startOfDay(day: string, timeZone: string, add = 0): string {
  const date = new Date(`${day}T00:00Z`);
  date.setUTCDate(date.getUTCDate() + add);
  return instantOf(date.toISOString().slice(0, 16), timeZone);
}

/** The text when it is a day of the calendar, `YYYY-MM-DD`. */
export function dayOf(text: string | null): string | null {
  const date = new Date(`${text}T00:00Z`);
  return text !== null && !Number.isNaN(date.getTime()) && date.toISOString().startsWith(`${text}T`) ? text : null;
}

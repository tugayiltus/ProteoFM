import { dayOf } from '../../shell/zonedTime';

/** The days that figures and lists are about. Today and a choice of days never stand together. */
export interface Period { today: boolean; from: string | null; to: string | null }

/** The days that the server accepts. */
const FIRST_DAY = '1900-01-01';
const LAST_DAY = '2999-12-31';

/** The day that an address names, or nothing when the server would refuse it. */
export const possibleDay = (text: string | null) => {
  const day = dayOf(text);
  return day !== null && day >= FIRST_DAY && day <= LAST_DAY ? day : null;
};

/** Reads the period of an address. What the server would refuse is left out, like every filter that an address invents. */
export function periodOf(text: (name: string) => string | null): Period {
  if (text('today') === 'true') {
    return { today: true, from: null, to: null };
  }

  const from = possibleDay(text('from'));
  const to = possibleDay(text('to'));
  return from && to && from > to ? { today: false, from: null, to: null } : { today: false, from, to };
}

export const isEmpty = ({ today, from, to }: Period) => !today && !from && !to;

/** The part of a question to the server that names the period. The server counts the days in the time zone of each site. */
export const periodQuery = ({ today, from, to }: Period) => ({
  ...(today && { today }),
  ...(from && { from }),
  ...(to && { to }),
});

/** The period as an address writes it. */
export const periodAddress = ({ today, from, to }: Period) => ({ today: today ? 'true' : null, from, to });

/** Another first or last day. The opposite day goes when the two would no longer make a period. */
export function withDay({ from, to }: Period, name: 'from' | 'to', day: string | null): Period {
  const next = { today: false, from, to, [name]: day };
  const isReversed = next.from !== null && next.to !== null && next.from > next.to;
  return isReversed ? { ...next, [name === 'from' ? 'to' : 'from']: null } : next;
}

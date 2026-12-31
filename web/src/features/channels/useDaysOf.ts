import { useState } from 'react';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { clockTime } from '../../shell/zonedTime';
import { addDays } from '../maintenance/days';
import { periodAddress, periodOf, withDay } from '../reports/period';

const DAY_LENGTH = 'YYYY-MM-DD'.length;
/** A week has seven days, the first one included. */
const REST_OF_WEEK = 6;

/** The first and the last day in the address. Without them it is the week that ends today. */
export function useDaysOf(address: ReturnType<typeof useAddressFilter>) {
  const { timeZone } = useDates();
  const [today] = useState(() => clockTime(Date.now(), timeZone).slice(0, DAY_LENGTH));
  const period = periodOf(address.text);
  const from = period.from ?? addDays(period.to ?? today, -REST_OF_WEEK);
  const to = period.to ?? (period.from ? addDays(from, REST_OF_WEEK) : today);
  return {
    from,
    to,
    change: (name: 'from' | 'to', day: string | null) => address.changeAll(periodAddress(withDay({ today: false, from, to }, name, day))),
  };
}

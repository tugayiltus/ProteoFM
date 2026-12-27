import { WEEKDAYS, weekdayName } from '../calendars/calendars';

/** The number of a weekday as the server counts it: Monday is 1. */
export const WEEKDAY_NUMBERS = WEEKDAYS.map((_, index) => index + 1);
/** A new shift is one of a working week. */
export const WORKING_DAYS = WEEKDAY_NUMBERS.slice(0, 5);

export const nameOfWeekday = (number: number, language: string) => {
  const day = WEEKDAYS[number - 1];
  return day ? weekdayName(day, language) : '';
};

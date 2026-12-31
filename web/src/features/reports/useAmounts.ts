import { useTranslation } from 'react-i18next';

const MINUTES_PER_HOUR = 60;
const HUNDRED = 100;
const MINUTES_PER_DAY = 24 * MINUTES_PER_HOUR;
/** Up to two days a person counts in hours. */
const LONGEST_IN_HOURS = 2 * MINUTES_PER_DAY;

/** The nearest whole percent. Only all is 100, and only nothing is 0. */
function percentOf(part: number, whole: number) {
  const rounded = Math.round((part / whole) * HUNDRED);
  return part > 0 && part < whole ? Math.min(Math.max(rounded, 1), HUNDRED - 1) : rounded;
}

/** The largest unit that still says something, and how many of it are full. */
function lengthOf(minutes: number): [number, 'minute' | 'hour' | 'day'] {
  if (minutes < MINUTES_PER_HOUR) {
    return [minutes, 'minute'];
  }

  return minutes < LONGEST_IN_HOURS ? [Math.floor(minutes / MINUTES_PER_HOUR), 'hour'] : [Math.floor(minutes / MINUTES_PER_DAY), 'day'];
}

/** Numbers, durations and shares in the language of the person. */
export function useAmounts() {
  const { i18n } = useTranslation();
  const write = (value: number, options: Intl.NumberFormatOptions = {}) => new Intl.NumberFormat(i18n.language, options).format(value);
  const hours = (value: number) => write(value, { style: 'unit', unit: 'hour', maximumFractionDigits: 1 });
  return {
    count: (value: number) => write(value),
    hours,
    hoursOf: (minutes: number) => hours(minutes / MINUTES_PER_HOUR),
    /** A length of time in words. */
    lasting: (minutes: number) => {
      const [value, unit] = lengthOf(minutes);
      return write(value, { style: 'unit', unit, unitDisplay: 'long' });
    },
    /** A share that the server has worked out. Its decimal stays, so that 49.7 % does not read like the 50 % that it misses. */
    share: (percent: number) => write(percent / HUNDRED, { style: 'percent', maximumFractionDigits: 1 }),
    percent: (part: number, whole: number) => write(percentOf(part, whole) / HUNDRED, { style: 'percent', maximumFractionDigits: 0 }),
  };
}

import { useTranslation } from 'react-i18next';
import type { MapPoint } from './fieldService';

const MINUTES_PER_HOUR = 60;
const MINUTES_PER_DAY = 1440;
/** Five digits after the point are about one metre. */
const COORDINATE_DIGITS = 5;

/** Writes lengths of time, distances and coordinates in the language of the interface. */
export function useMeasures() {
  const { i18n } = useTranslation();
  const unit = (value: number, name: 'day' | 'hour' | 'minute' | 'meter' | 'kilometer') => (
    new Intl.NumberFormat(i18n.language, { style: 'unit', unit: name, unitDisplay: 'short', maximumFractionDigits: name === 'kilometer' ? 1 : 0 }).format(value)
  );
  const degrees = (value: number) => new Intl.NumberFormat(i18n.language, { minimumFractionDigits: COORDINATE_DIGITS, maximumFractionDigits: COORDINATE_DIGITS }).format(value);
  const write = (parts: readonly { value: number; name: 'day' | 'hour' | 'minute' }[]) => {
    const first = parts.findIndex(({ value }) => value > 0);
    return first < 0
      ? unit(0, 'minute')
      : parts.slice(first, first + 2).filter(({ value }) => value > 0).map(({ value, name }) => unit(value, name)).join(' ');
  };
  return {
    /** The two largest parts are enough: nobody needs the minutes of a delay of days. */
    span: (minutes: number) => write([
      { value: Math.floor(minutes / MINUTES_PER_DAY), name: 'day' },
      { value: Math.floor((minutes % MINUTES_PER_DAY) / MINUTES_PER_HOUR), name: 'hour' },
      { value: minutes % MINUTES_PER_HOUR, name: 'minute' },
    ]),
    /** Time of work in hours and minutes. Days would be misleading, because a day of work is no 24 hours. */
    workTime: (minutes: number) => write([
      { value: Math.floor(minutes / MINUTES_PER_HOUR), name: 'hour' },
      { value: minutes % MINUTES_PER_HOUR, name: 'minute' },
    ]),
    meters: (value: number) => unit(value, 'meter'),
    kilometers: (value: number) => unit(value, 'kilometer'),
    point: ({ latitude, longitude }: MapPoint) => `${degrees(latitude)} / ${degrees(longitude)}`,
  };
}

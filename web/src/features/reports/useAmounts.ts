import { useTranslation } from 'react-i18next';

const MINUTES_PER_HOUR = 60;

/** Numbers, durations and shares in the language of the person. */
export function useAmounts() {
  const { i18n } = useTranslation();
  const write = (value: number, options: Intl.NumberFormatOptions = {}) => new Intl.NumberFormat(i18n.language, options).format(value);
  const hours = (value: number) => write(value, { style: 'unit', unit: 'hour', maximumFractionDigits: 1 });
  return {
    count: (value: number) => write(value),
    hours,
    hoursOf: (minutes: number) => hours(minutes / MINUTES_PER_HOUR),
    percent: (part: number, whole: number) => write(part / whole, { style: 'percent', maximumFractionDigits: 0 }),
  };
}

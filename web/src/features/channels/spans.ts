import { useTranslation } from 'react-i18next';

/** The longest first. The names are those of `Intl`. */
export const SPAN_UNITS = ['day', 'hour', 'minute', 'second'] as const;
export type SpanUnit = (typeof SPAN_UNITS)[number];

export const SECONDS: Readonly<Record<SpanUnit, number>> = { day: 86_400, hour: 3600, minute: 60, second: 1 };

/** A time in the largest unit that needs no fraction: 900 seconds are 15 minutes. */
export function splitSpan(seconds: number): { count: number; unit: SpanUnit } {
  const unit = SPAN_UNITS.find((one) => seconds % SECONDS[one] === 0) ?? 'second';
  return { count: seconds / SECONDS[unit], unit };
}

/** Writes a time in words, such as `3 hours 20 minutes`. It names the two largest units, because nobody needs the rest. */
export function useSpans() {
  const { i18n } = useTranslation();
  return (seconds: number) => {
    const first = SPAN_UNITS.findIndex((unit) => seconds >= SECONDS[unit]);
    if (first < 0) {
      return new Intl.NumberFormat(i18n.language, { style: 'unit', unit: 'second', unitDisplay: 'long' }).format(seconds);
    }

    let rest = seconds;
    return SPAN_UNITS.slice(first, first + 2).flatMap((unit) => {
      const count = Math.floor(rest / SECONDS[unit]);
      rest -= count * SECONDS[unit];
      return count === 0 ? [] : [new Intl.NumberFormat(i18n.language, { style: 'unit', unit, unitDisplay: 'long' }).format(count)];
    }).join(' ');
  };
}

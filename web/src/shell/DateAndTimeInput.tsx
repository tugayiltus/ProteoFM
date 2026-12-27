import { DateTimeInput, type DateTimeInputProps } from '@astryxdesign/core/DateTimeInput';
import { parseTimeInput } from '@astryxdesign/core/utils';
import { useEffect, useEffectEvent, useState } from 'react';
import { usePartErrors } from './usePartErrors';
import { isClockTime } from './zonedTime';

const BOTH_HALVES = '.astryx-date-time-input';
const TIME_HALF = '.astryx-date-time-input-time-segment input:not([readonly])';

/** The text of the time half that the field refuses. The mark alone does not say it: a fault of the whole field marks both halves. */
function unreadTimeIn(field: Element): { text: string } | null {
  const input = field.querySelector<HTMLInputElement>(TIME_HALF);
  const isRefused = input?.getAttribute('aria-invalid') === 'true' && input.value.trim() !== '' && parseTimeInput(input.value) === null;
  return isRefused ? { text: input.value } : null;
}

type Props = Omit<DateTimeInputProps, 'ref' | 'value' | 'onChange' | 'onEntryErrorChange'> & {
  /** The date and the time on a clock, `YYYY-MM-DDTHH:mm`, or an empty text. */
  value: string;
  onChange: (value: string) => void;
  /** Hears of a text in either half that cannot be read. The value before it stays in the form then and must not be saved. */
  onEntryErrorChange: (error: object | null) => void;
};

/**
 * The field for a date with a time. The one of Astryx reports only a date that it cannot read, and keeps a refused time to itself.
 * So the time half is read from the page whenever its text or its mark changes.
 */
export function DateAndTimeInput({ value, onChange, onEntryErrorChange, ...field }: Props) {
  const [dateInput, setDateInput] = useState<HTMLInputElement | null>(null);
  const part = usePartErrors(onEntryErrorChange);
  const reportTime = useEffectEvent((error: object | null) => part('time')(error));

  useEffect(() => {
    const both = dateInput?.closest(BOTH_HALVES);
    if (!both) {
      return undefined;
    }

    const observer = new MutationObserver(() => reportTime(unreadTimeIn(both)));
    observer.observe(both, { subtree: true, attributes: true, attributeFilter: ['value', 'aria-invalid', 'readonly'] });
    return () => {
      observer.disconnect();
      reportTime(null);
    };
  }, [dateInput]);

  return (
    <DateTimeInput
      {...field}
      ref={setDateInput}
      value={isClockTime(value) ? value : undefined}
      onChange={(next) => onChange(next ?? '')}
      onEntryErrorChange={part('date')}
    />
  );
}

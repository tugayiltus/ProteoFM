import { useRef } from 'react';
import { ApiError } from '../../api/client';
import type { components } from '../../api/schema';
import type { Form } from '../../shell/useForm';
import { oneOf } from '../assets/assets';
import { readDays } from '../calendars/calendars';
import { minuteOf, RECURRENCE_UNITS, timeOf } from '../workOrders/repetition';

const BAD_REQUEST = 400;
const FIRST_HOUR = '08:00';

/** When something comes back: the terms that a maintenance plan and an inspection program share. */
export type Schedule = Pick<
  components['schemas']['MaintenanceTerms'],
  'unit' | 'every' | 'startsOn' | 'endsOn' | 'localMinute' | 'timeZone' | 'months' | 'skippedDays'
>;
export type ScheduleName = keyof Schedule;

/** The schedule as a form keeps it. */
export const scheduleValues = (schedule: Schedule | undefined, timeZone: string): Record<ScheduleName, string> => ({
  unit: schedule?.unit ?? 'Month',
  every: schedule?.every.toString() ?? '1',
  startsOn: schedule?.startsOn ?? '',
  localMinute: schedule ? timeOf(schedule.localMinute) : FIRST_HOUR,
  endsOn: schedule?.endsOn ?? '',
  timeZone: schedule?.timeZone ?? timeZone,
  months: schedule?.months.join() ?? '',
  skippedDays: schedule?.skippedDays.join('\n') ?? '',
});

export const REQUIRED_SCHEDULE = ['unit', 'every', 'startsOn', 'localMinute', 'timeZone'] as const satisfies readonly ScheduleName[];

/** A refusal of the form itself, in the shape of one from the server. */
export const refused = (fields: Record<string, string[]>) => new ApiError(BAD_REQUEST, 'validation.failed', fields);

/** An input keeps a text that it cannot read to itself, so the form would send the value before it. */
export function useWrongEntries() {
  const wrong = useRef<Record<string, boolean>>({});
  return {
    watch: (name: string) => (error: object | null) => {
      wrong.current[name] = error !== null;
    },
    names: () => Object.keys(wrong.current).filter((name) => wrong.current[name]),
  };
}

export type Watch = ReturnType<typeof useWrongEntries>['watch'];

/** The schedule of a form as the server wants it, or an error beside each field that cannot be read. */
export function readSchedule(values: Record<ScheduleName, string>, wrong: string[]): Schedule {
  const skippedDays = readDays(values.skippedDays);
  const localMinute = minuteOf(values.localMinute);
  if (wrong.length > 0 || skippedDays === null || localMinute === null) {
    throw refused({
      ...Object.fromEntries(wrong.map((name) => [name, ['invalid']])),
      ...(skippedDays === null && { skippedDays: ['calendar.wrong_holidays'] }),
      ...(localMinute === null && { localMinute: ['invalid'] }),
    });
  }

  return {
    unit: oneOf(RECURRENCE_UNITS, values.unit) ?? 'Month',
    every: Number(values.every),
    startsOn: values.startsOn,
    endsOn: values.endsOn || null,
    localMinute,
    timeZone: values.timeZone,
    months: values.months ? values.months.split(',').map(Number) : [],
    skippedDays,
  };
}

/** The properties of an input for a whole number. It has no limits: it would change a number out of range, and the server says what is allowed. */
export function numberInput<K extends string>({ field, set, watch, name }: {
  field: Form<K>['field']; set: (name: K, value: string) => void; watch: Watch; name: K;
}) {
  const { value, ...more } = field(name);
  return {
    ...more,
    value: value === '' ? null : Number(value),
    onChange: (next: number | null | undefined) => set(name, next?.toString() ?? ''),
    onEntryErrorChange: watch(name),
    isIntegerOnly: true,
    hasClear: true,
  } as const;
}

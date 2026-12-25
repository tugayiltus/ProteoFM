import { DateInput, type DateInputProps } from '@astryxdesign/core/DateInput';
import type { Form } from '../../shell/useForm';

type Day = NonNullable<DateInputProps['value']>;

const isDay = (text: string): text is Day => /^\d{4}-\d{2}-\d{2}$/.test(text);

/** A calendar day. It stays text all the way, so no time zone can move it. */
export function DayInput({ label, input, ...more }: Pick<DateInputProps, 'description' | 'onEntryErrorChange'> & {
  label: string;
  input: Omit<ReturnType<Form<string>['field']>, 'htmlName'>;
}) {
  const { value, onChange, isRequired, status } = input;
  return (
    <DateInput
      label={label}
      value={isDay(value) ? value : undefined}
      onChange={(day) => onChange(day ?? '')}
      isRequired={isRequired}
      hasClear
      {...more}
      {...(status && { status })}
    />
  );
}

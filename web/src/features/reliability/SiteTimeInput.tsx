import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import type { Form } from '../../shell/useForm';
import { isClockTime } from '../../shell/zonedTime';

interface Props {
  label: string;
  /** Whose clocks count, and what an empty time means. */
  description: string;
  input: ReturnType<Form<string>['field']>;
  onEntry: (isWrong: boolean) => void;
}

/** A time on the clocks of one time zone. */
export function SiteTimeInput({ label, description, input: { value, htmlName: _name, onChange, ...input }, onEntry }: Props) {
  return (
    <DateTimeInput
      label={label}
      description={description}
      value={isClockTime(value) ? value : undefined}
      onChange={(next) => onChange(next ?? '')}
      onEntryErrorChange={(error) => onEntry(error !== null)}
      {...input}
    />
  );
}

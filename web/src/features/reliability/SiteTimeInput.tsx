import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import type { Form } from '../../shell/useForm';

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
    <DateAndTimeInput
      label={label}
      description={description}
      value={value}
      onChange={onChange}
      onEntryErrorChange={(error) => onEntry(error !== null)}
      {...input}
    />
  );
}

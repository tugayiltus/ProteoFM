import { useTranslation } from 'react-i18next';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import type { Form } from '../../shell/useForm';

/** A day with a time, as the clocks of the site show it. */
export function MomentInput({ label, timeZone, input, onEntryErrorChange }: {
  label: string; timeZone: string; input: ReturnType<Form<string>['field']>; onEntryErrorChange: (error: object | null) => void;
}) {
  const { t } = useTranslation();
  const { value, htmlName: _name, onChange, ...more } = input;
  return (
    <DateAndTimeInput
      label={label}
      description={t('workOrders.dueHelp', { zone: timeZone })}
      value={value}
      onChange={onChange}
      onEntryErrorChange={onEntryErrorChange}
      {...more}
    />
  );
}

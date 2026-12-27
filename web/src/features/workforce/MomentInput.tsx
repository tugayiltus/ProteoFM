import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { isClockTime } from '../../shell/zonedTime';

/** A day with a time, as the clocks of the site show it. */
export function MomentInput({ label, timeZone, input, onEntryErrorChange }: {
  label: string; timeZone: string; input: ReturnType<Form<string>['field']>; onEntryErrorChange: (error: object | null) => void;
}) {
  const { t } = useTranslation();
  const { value, htmlName: _name, onChange, ...more } = input;
  return (
    <DateTimeInput
      label={label}
      description={t('workOrders.dueHelp', { zone: timeZone })}
      value={isClockTime(value) ? value : undefined}
      onChange={(next) => onChange(next ?? '')}
      onEntryErrorChange={onEntryErrorChange}
      {...more}
    />
  );
}

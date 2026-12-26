import { TextArea } from '@astryxdesign/core/TextArea';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { minuteOf } from '../workOrders/repetition';
import type { useDateEntries } from './useDateEntries';

type DateName = 'day' | 'localMinute' | 'reason';

const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;

/** Another day and time with the reason for it. */
export function DateFields({ field, dayLabel, timeZone, reasonHelp, watch }: {
  field: Form<DateName>['field'];
  dayLabel: string;
  timeZone: string;
  reasonHelp: string;
  watch: ReturnType<typeof useDateEntries>['watch'];
}) {
  const { t } = useTranslation();
  const { htmlName: _name, value: time, onChange: changeTime, ...timeField } = field('localMinute');
  return (
    <>
      <DayInput label={dayLabel} input={field('day')} onEntryErrorChange={watch('day')} />
      <TimeInput
        label={t('workPage.time')}
        description={t('workOrders.dueHelp', { zone: timeZone })}
        value={isTime(time) ? time : undefined}
        onChange={(value) => changeTime(value ?? '')}
        onEntryErrorChange={watch('localMinute')}
        {...timeField}
      />
      <TextArea {...field('reason')} label={t('approvals.reason')} description={reasonHelp} />
    </>
  );
}

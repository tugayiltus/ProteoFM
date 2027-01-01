import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { timeZonesWith } from '../../shell/timeZones';
import type { Form } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { minuteOf, RECURRENCE_UNITS } from '../workOrders/repetition';
import { numberInput, type ScheduleName, type Watch } from './schedule';

const MONTHS = Array.from({ length: 12 }, (_, index) => String(index + 1));

const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;

interface Props {
  field: Form<ScheduleName>['field'];
  set: (name: ScheduleName, value: string) => void;
  watch: Watch;
  /** What the groups and the days say about the thing that comes back. */
  texts: { title: string; help: string; startsOnHelp: string; endsOnHelp: string; exceptionsHelp: string };
}

/** The interval, the first and the last day, and the exceptions of something that comes back. */
export function ScheduleFields({ field, set, watch, texts }: Props) {
  const { t, i18n } = useTranslation();
  const { value: months } = field('months');
  const { value: timeZone } = field('timeZone');
  const { htmlName: _name, value: time, onChange: changeTime, ...timeField } = field('localMinute');
  const monthName = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  return (
    <>
      <SettingsGroup title={texts.title} help={texts.help}>
        <NumberInput {...numberInput({ field, set, watch, name: 'every' })} label={t('workPage.every')} />
        <Selector
          {...field('unit')}
          label={t('workPage.unit')}
          options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
        />
        <DayInput
          label={t('maintenance.startsOn')}
          description={texts.startsOnHelp}
          input={field('startsOn')}
          onEntryErrorChange={watch('startsOn')}
        />
        <TimeInput
          label={t('workPage.time')}
          value={isTime(time) ? time : undefined}
          onChange={(value) => changeTime(value ?? '')}
          onEntryErrorChange={watch('localMinute')}
          {...timeField}
        />
        <Selector
          {...field('timeZone')}
          label={t('field.timeZone')}
          options={timeZonesWith(timeZone)}
          hasSearch
        />
        <DayInput
          label={t('workPage.endsOn')}
          description={texts.endsOnHelp}
          input={field('endsOn')}
          onEntryErrorChange={watch('endsOn')}
        />
      </SettingsGroup>
      <SettingsGroup title={t('maintenance.exceptions')} help={texts.exceptionsHelp}>
        <MultiSelector
          label={t('maintenance.months')}
          placeholder={t('maintenance.everyMonth')}
          options={MONTHS.map((value) => ({ value, label: monthName.format(new Date(Date.UTC(2000, Number(value) - 1))) }))}
          value={months ? months.split(',') : []}
          onChange={(next) => set('months', MONTHS.filter((one) => next.includes(one)).join())}
          triggerDisplay="labels"
        />
        <TextArea
          {...field('skippedDays')}
          label={t('maintenance.skippedDays')}
          description={t('calendars.holidaysHelp')}
          hasSpellCheck={false}
        />
      </SettingsGroup>
    </>
  );
}

import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import type { Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { MomentInput } from './MomentInput';
import type { BookingField, EntryError } from './booking';
import { useAllPeopleOfSite } from './workforce';

/** Person, time and length. Whoever cannot drag, chooses here. */
export function BookingFields({ site, timeZone, field, watch, personRef }: {
  site: string;
  timeZone: string;
  field: (name: BookingField) => ReturnType<Form<string>['field']>;
  watch: (name: BookingField) => (error: EntryError) => void;
  /** For a dialog that fills in the person and leads on to this field. */
  personRef?: Ref<HTMLButtonElement>;
}) {
  const { t } = useTranslation();
  const { data: people, error } = useAllPeopleOfSite(site);
  const { value: minutes, onChange: changeMinutes, ...length } = field('minutes');
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...field('membershipId')}
        ref={personRef}
        label={t('members.person')}
        placeholder={t('common.choose')}
        options={(people ?? []).map(({ id, name }) => ({ value: id, label: name }))}
        hasSearch
      />
      <MomentInput label={t('workforce.startsAt')} timeZone={timeZone} input={field('startsAt')} onEntryErrorChange={watch('startsAt')} />
      <NumberInput
        {...length}
        label={t('schedule.length')}
        units={t('workOrders.minutes')}
        value={minutes === '' ? null : Number(minutes)}
        onChange={(next: number | null | undefined) => changeMinutes(next?.toString() ?? '')}
        onEntryErrorChange={watch('minutes')}
        isIntegerOnly
        hasClear
      />
    </>
  );
}

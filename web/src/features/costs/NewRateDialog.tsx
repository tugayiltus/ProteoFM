import { Selector } from '@astryxdesign/core/Selector';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm, type Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { SiteSelector } from '../purchasing/SiteSelector';
import { useAllSkills } from '../workforce/workforce';
import { CostDialog } from './CostDialog';
import { RATE_OWNERS, usePlanChanges } from './rates';

const FIELD_OF_OWNER = { facility: 'facilityId', person: 'membershipId', skill: 'skillId' } as const;
const ownerFrom = (value: string) => oneOf(RATE_OWNERS, value) ?? 'facility';

function SkillSelector({ field }: { field: ReturnType<Form<string>['field']> }) {
  const { t } = useTranslation();
  const { data, error } = useAllSkills();
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...field}
        label={t('rates.owners.skill')}
        placeholder={t('common.choose')}
        options={(data ?? []).filter(({ isActive }) => isActive).map(({ id, name }) => ({ value: id, label: name }))}
        hasSearch
      />
    </>
  );
}

/** A rate from a day on. A rate of a person or a skill counts at every site, so it needs the right in the whole organization. */
export function NewRateDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const numbers = useNumbers();
  const { addRate } = usePlanChanges();
  const [person, setPerson] = useState<PersonItem | null>(null);
  const form = useForm({
    initial: { owner: 'facility', facilityId: '', membershipId: '', skillId: '', hourlyRate: '', currency: '', startsOn: '' },
    required: ({ owner }) => [FIELD_OF_OWNER[ownerFrom(owner)], 'hourlyRate', 'currency', 'startsOn'],
    submit: async (values) => {
      numbers.check(['hourlyRate']);
      numbers.check(['startsOn'], 'invalid');
      const field = FIELD_OF_OWNER[ownerFrom(values.owner)];
      await numbers.explain(['startsOn'], () => addRate({
        [field]: values[field],
        hourlyRate: Number(values.hourlyRate),
        currency: values.currency.trim().toUpperCase(),
        startsOn: values.startsOn,
      }), 'invalid');
      onClose();
    },
  });
  const owner = ownerFrom(form.values.owner);
  const isEverywhere = isAllowed(account, 'ManageCosts');
  const owners = RATE_OWNERS.filter((name) => name === 'facility'
    || (isEverywhere && isAllowedSomewhere(account, name === 'person' ? 'ViewMembers' : 'ManageWorkOrders')));
  return (
    <CostDialog title={t('rates.add')} saveLabel={t('rates.add')} form={form} onClose={onClose}>
      <Selector
        {...form.field('owner')}
        label={t('rates.owner')}
        description={t('rates.ownerHelp')}
        options={owners.map((value) => ({ value, label: t(`rates.owners.${value}`) }))}
      />
      {owner === 'facility' && <SiteSelector permissions={['ManageCosts']} field={form.field('facilityId')} />}
      {owner === 'person' && (
        <PeoplePicker
          label={t('rates.owners.person')}
          chosen={person ? [person] : []}
          onChange={([chosen]) => {
            setPerson(chosen ?? null);
            form.set('membershipId', chosen?.id ?? '');
          }}
          isSingle
          status={form.field('membershipId').status}
        />
      )}
      {owner === 'skill' && <SkillSelector field={form.field('skillId')} />}
      <NumberField label={t('rates.hourlyRate')} field={form.field('hourlyRate')} numbers={numbers} />
      <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
      <DayInput
        label={t('rates.startsOn')}
        description={t('rates.startsOnHelp')}
        input={form.field('startsOn')}
        onEntryErrorChange={numbers.watch('startsOn')}
      />
    </CostDialog>
  );
}

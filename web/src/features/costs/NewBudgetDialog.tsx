import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { DepartmentPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { SiteSelector } from '../purchasing/SiteSelector';
import { CostDialog } from './CostDialog';
import { usePlanChanges } from './rates';

/** The money that a department may spend at one site in some time. */
export function NewBudgetDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { addBudget } = usePlanChanges();
  const [department, setDepartment] = useState<Entry | null>(null);
  const form = useForm({
    initial: { facilityId: '', departmentId: '', startsOn: '', endsOn: '', amount: '', currency: '' },
    required: ['facilityId', 'departmentId', 'startsOn', 'endsOn', 'amount', 'currency'],
    submit: async (values) => {
      numbers.check(['amount']);
      numbers.check(['startsOn', 'endsOn'], 'invalid');
      await numbers.explain(['startsOn', 'endsOn'], () => addBudget({
        facilityId: values.facilityId,
        departmentId: values.departmentId,
        startsOn: values.startsOn,
        endsOn: values.endsOn,
        amount: Number(values.amount),
        currency: values.currency.trim().toUpperCase(),
      }), 'invalid');
      onClose();
    },
  });
  return (
    <CostDialog title={t('budgets.add')} saveLabel={t('budgets.add')} form={form} onClose={onClose}>
      <SiteSelector permissions={['ManageCosts']} field={form.field('facilityId')} />
      <DepartmentPicker
        value={department}
        onChange={(next) => {
          setDepartment(next);
          form.set('departmentId', next?.id ?? '');
        }}
        status={form.field('departmentId').status}
        isRequired
      />
      <DayInput label={t('period.from')} input={form.field('startsOn')} onEntryErrorChange={numbers.watch('startsOn')} />
      <DayInput label={t('period.to')} input={form.field('endsOn')} onEntryErrorChange={numbers.watch('endsOn')} />
      <NumberField label={t('budgets.planned')} field={form.field('amount')} numbers={numbers} />
      <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
    </CostDialog>
  );
}

import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { CurrencyField } from '../parts/CurrencyField';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { useMoney } from '../purchasing/useMoney';
import type { VendorJobItem } from '../vendors/vendors';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { CostDialog } from './CostDialog';
import { priceOfHours, useCostChanges } from './costs';

const BASES = ['hours', 'invoice'] as const;
const HOURS: (typeof BASES)[number] = 'hours';

/** What the job of a vendor on this work costs: its hours at the agreed price, or its invoice. The server counts a job once. */
export function ServiceDialog({ workOrder, jobs, onClose }: { workOrder: WorkOrderDetails; jobs: VendorJobItem[]; onClose: () => void }) {
  const { t, i18n } = useTranslation();
  const { money } = useMoney();
  const numbers = useNumbers();
  const { add } = useCostChanges();
  const form = useForm({
    initial: {
      vendorJobId: jobs.length === 1 ? jobs[0]?.id ?? '' : '', basis: HOURS, minutes: '', hourlyRate: '', amount: '', currency: '', costOn: '',
      description: '',
    },
    required: ({ basis }) => [
      'vendorJobId', ...(basis === HOURS ? ['minutes', 'hourlyRate'] as const : ['amount'] as const), 'currency', 'costOn', 'description',
    ],
    submit: async (values) => {
      const isHours = values.basis === HOURS;
      numbers.check(isHours ? ['minutes', 'hourlyRate'] : ['amount']);
      numbers.check(['costOn'], 'invalid');
      const minutes = Number(values.minutes);
      const hourlyRate = Number(values.hourlyRate);
      await add({
        facilityId: workOrder.facilityId,
        workOrderId: workOrder.id,
        kind: 'OutsideService',
        vendorId: jobs.find(({ id }) => id === values.vendorJobId)?.vendor.id ?? null,
        vendorJobId: values.vendorJobId,
        costOn: values.costOn,
        currency: values.currency.trim().toUpperCase(),
        description: values.description.trim(),
        amount: isHours ? priceOfHours(minutes, hourlyRate) : Number(values.amount),
        ...(isHours && { minutes, hourlyRate }),
      });
      onClose();
    },
  });
  const { basis, minutes, hourlyRate, currency } = form.values;
  const written = (amount: number) => (currency ? money(amount, currency) : new Intl.NumberFormat(i18n.language).format(amount));
  return (
    <CostDialog title={t('costs.addService')} subtitle={workOrder.title} saveLabel={t('costs.addService')} form={form} onClose={onClose}>
      <Selector
        {...form.field('vendorJobId')}
        label={t('costs.serviceJob')}
        description={t('costs.serviceOnce')}
        placeholder={t('common.choose')}
        options={jobs.map(({ id, vendor, instructions }) => ({ value: id, label: `${vendor.name} · ${instructions}` }))}
      />
      <Selector
        {...form.field('basis')}
        label={t('costs.basis')}
        options={BASES.map((value) => ({ value, label: t(`costs.bases.${value}`) }))}
      />
      {basis === HOURS ? (
        <>
          <NumberField label={t('costs.serviceMinutes')} field={form.field('minutes')} numbers={numbers} units={t('workOrders.minutes')} isInteger />
          <NumberField label={t('rates.hourlyRate')} field={form.field('hourlyRate')} numbers={numbers} />
        </>
      ) : <NumberField label={t('costs.amount')} field={form.field('amount')} numbers={numbers} />}
      <CurrencyField field={form.field('currency')} />
      {/* The line appears when the price is left. Above the next field it would push that field away from the click that leaves the price. */}
      {basis === HOURS && minutes !== '' && hourlyRate !== '' && (
        <Text aria-live="polite">{t('costs.serviceAmount', { amount: written(priceOfHours(Number(minutes), Number(hourlyRate))) })}</Text>
      )}
      <DayInput label={t('costs.day')} input={form.field('costOn')} onEntryErrorChange={numbers.watch('costOn')} />
      <TextArea {...form.field('description')} label={t('costs.description')} />
    </CostDialog>
  );
}

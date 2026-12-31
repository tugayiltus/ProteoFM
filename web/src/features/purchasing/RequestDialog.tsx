import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { useLocationTree } from '../locations/locations';
import { NumberField, PartPicker } from '../parts/StockFields';
import { partLabel, useAllWarehouses, type PartEntry } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import { useNumbers } from '../parts/useNumbers';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { PurchaseDialog } from './PurchaseDialog';
import { usePurchaseChanges, type PurchaseNeed } from './purchasing';

const NUMBERS = ['quantity'] as const;

function useSubmit(numbers: ReturnType<typeof useNumbers>, onClose: () => void) {
  const { request } = usePurchaseChanges();
  return async (place: { facilityId: string; workOrderId?: string; categoryId?: string | null }, values: Record<Name, string>) => {
    numbers.check(NUMBERS);
    numbers.check(['neededOn'], 'invalid');
    await numbers.explain(NUMBERS, () => request({
      ...place,
      partId: values.partId,
      quantity: Number(values.quantity),
      warehouseId: values.warehouseId || null,
      neededOn: values.neededOn || null,
      note: values.note.trim() || null,
    }));
    onClose();
  };
}

const EMPTY = { partId: '', quantity: '', warehouseId: '', neededOn: '', note: '' };
type Name = keyof typeof EMPTY;
type Fields = Pick<ReturnType<typeof useForm<Name>>, 'field'>;

/** What every request can say besides the part. */
function MoreFields({ form, facilityId, numbers, units }: {
  form: Fields; facilityId: string; numbers: ReturnType<typeof useNumbers>; units: string | undefined;
}) {
  const { t } = useTranslation();
  const { data: warehouses, error } = useAllWarehouses();
  return (
    <>
      <NumberField label={t('stock.quantity')} field={form.field('quantity')} numbers={numbers} units={units} />
      <ProblemBanner error={error} />
      <Selector
        {...form.field('warehouseId')}
        label={t('purchases.deliverTo')}
        description={t('purchases.deliverToHelp')}
        placeholder={t('warehouses.any')}
        options={(warehouses ?? []).filter((item) => item.isActive && item.facilityId === facilityId)
          .map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` }))}
        hasClear
        hasSearch
        onChange={(value: string | null) => form.field('warehouseId').onChange(value ?? '')}
      />
      <DayInput label={t('purchases.neededOn')} input={form.field('neededOn')} onEntryErrorChange={numbers.watch('neededOn')} />
      <TextArea {...form.field('note')} label={t('purchases.note')} description={t('purchases.noteHelp')} />
    </>
  );
}

/** Asks for what one work order still lacks of a part. */
export function WorkRequestDialog({ workOrder, need, quantity = need.missing, onClose }: {
  workOrder: { id: string; facilityId: string }; need: PurchaseNeed;
  /** What another page counted. Never more than what is still missing. */
  quantity?: number; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const submit = useSubmit(numbers, onClose);
  const form = useForm<Name>({
    initial: { ...EMPTY, partId: need.partId, quantity: Math.min(quantity, need.missing).toString() },
    required: ['quantity'],
    submit: (values) => submit({ facilityId: workOrder.facilityId, workOrderId: workOrder.id }, values),
  });
  return (
    <PurchaseDialog
      title={t('purchases.ask')}
      subtitle={partLabel({ sku: need.sku, name: need.partName })}
      saveLabel={t('purchases.ask')}
      form={form}
      onClose={onClose}
    >
      <Text>{t('purchases.stillMissing', { amount: amount(need.missing, need.unit) })}</Text>
      <MoreFields form={form} facilityId={workOrder.facilityId} numbers={numbers} units={t(`parts.unitShort.${need.unit}`)} />
    </PurchaseDialog>
  );
}

/** Asks for a part of a site, without a work order. */
export function RequestDialog({ start, onClose }: {
  /** What another page has filled in already. */
  start?: { part: PartEntry; facilityId: string; quantity: string }; onClose: () => void;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const numbers = useNumbers();
  const submit = useSubmit(numbers, onClose);
  const { data: tree, error } = useLocationTree();
  const categories = useAllRequestCategories();
  const [part, setPart] = useState<PartEntry | null>(start?.part ?? null);
  const form = useForm<Name | 'facilityId' | 'categoryId'>({
    initial: { ...EMPTY, partId: start?.part.id ?? '', quantity: start?.quantity ?? '', facilityId: start?.facilityId ?? '', categoryId: '' },
    required: ['facilityId', 'partId', 'quantity'],
    submit: ({ facilityId, categoryId, ...values }) => submit({ facilityId, categoryId: categoryId || null }, values),
  });
  const sites = (tree ?? []).filter((item) => item.kind === 'Facility' && item.isActive && isAllowedIn(account, 'RequestPurchases', item.id));
  return (
    <PurchaseDialog title={t('purchases.ask')} saveLabel={t('purchases.ask')} form={form} onClose={onClose}>
      <ProblemBanner error={error ?? categories.error} />
      <Selector
        {...form.field('facilityId')}
        label={t('members.site')}
        placeholder={t('common.choose')}
        options={sites.map((item) => namedOption(t, item))}
        onChange={(value) => {
          form.set('facilityId', value);
          form.set('warehouseId', '');
        }}
        hasSearch
      />
      <PartPicker
        value={part}
        onChange={(next) => {
          setPart(next);
          form.set('partId', next?.id ?? '');
        }}
        status={form.field('partId').status}
      />
      <Selector
        {...form.field('categoryId')}
        label={t('purchases.category')}
        description={t('purchases.categoryHelp')}
        placeholder={t('purchases.noCategory')}
        options={(categories.data ?? []).filter((item) => item.isActive).map(({ id, name }) => ({ value: id, label: name }))}
        hasClear
        hasSearch
        onChange={(value: string | null) => form.set('categoryId', value ?? '')}
      />
      <MoreFields
        form={form}
        facilityId={form.values.facilityId}
        numbers={numbers}
        units={part ? t(`parts.unitShort.${part.unit}`) : undefined}
      />
    </PurchaseDialog>
  );
}

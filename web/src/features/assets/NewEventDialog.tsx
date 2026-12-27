import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { VendorPicker } from '../purchasing/VendorPicker';
import { VendorDialog } from '../vendors/VendorDialog';
import { DayInput } from './DayInput';
import { AGREEMENTS, ENTERED_EVENTS, useAssetLife } from './assetEvents';
import { oneOf, useRefreshAssets, type AssetDetails, type Entry } from './assets';

/** A step in the life of the asset. An installation and a warranty also change the days on its card. */
export function NewEventDialog({ asset, onClose }: { asset: AssetDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const numbers = useNumbers();
  const refresh = useRefreshAssets();
  const { addEvent } = useAssetLife(asset.id);
  const [vendor, setVendor] = useState<Entry | null>(null);
  const seesCosts = isAllowedIn(account, 'ViewStockCosts', asset.facilityId);
  const form = useForm({
    initial: { kind: '', occurredOn: '', endsOn: '', amount: '', currency: '', vendorId: '', reference: '', note: '' },
    required: ({ amount }) => ['kind', 'occurredOn', ...(amount ? ['currency' as const] : [])],
    submit: async (values) => {
      const kind = oneOf(ENTERED_EVENTS, values.kind) ?? 'Purchase';
      const lasts = oneOf(AGREEMENTS, kind) !== null;
      numbers.check(['amount']);
      numbers.check(['occurredOn', ...(lasts ? ['endsOn'] : [])], 'invalid');
      await numbers.explain(['occurredOn', 'endsOn'], () => addEvent({
        kind,
        occurredOn: values.occurredOn,
        version: asset.version,
        ...(lasts && values.endsOn && { endsOn: values.endsOn }),
        ...(values.amount && { amount: Number(values.amount), currency: values.currency.trim().toUpperCase() }),
        ...(values.vendorId && { vendorId: values.vendorId }),
        ...(values.reference.trim() && { reference: values.reference.trim() }),
        ...(values.note.trim() && { note: values.note.trim() }),
      }), 'invalid');
      onClose();
    },
  });
  const lasts = oneOf(AGREEMENTS, form.values.kind) !== null;
  return (
    <VendorDialog title={t('assetLife.add')} subtitle={asset.name} saveLabel={t('assetLife.add')} form={form} refresh={refresh} onClose={onClose}>
      <Selector
        {...form.field('kind')}
        label={t('assetLife.kind')}
        description={t('assetLife.kindHelp')}
        placeholder={t('common.choose')}
        options={ENTERED_EVENTS.map((value) => ({ value, label: t(`assetLife.kinds.${value}`) }))}
      />
      <DayInput
        label={t(lasts ? 'period.from' : 'assetLife.day')}
        input={form.field('occurredOn')}
        onEntryErrorChange={numbers.watch('occurredOn')}
      />
      {lasts && <DayInput label={t('period.to')} input={form.field('endsOn')} onEntryErrorChange={numbers.watch('endsOn')} />}
      {seesCosts && (
        <NumberField label={t('assetLife.amount')} description={t('assetLife.amountHelp')} field={form.field('amount')} numbers={numbers} />
      )}
      {seesCosts && <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />}
      {isAllowedIn(account, 'ViewVendors', asset.facilityId) && (
        <VendorPicker
          value={vendor}
          onChange={(next) => {
            setVendor(next);
            form.set('vendorId', next?.id ?? '');
          }}
          status={form.field('vendorId').status}
        />
      )}
      <TextInput {...form.field('reference')} label={t('assetLife.reference')} description={t('assetLife.referenceHelp')} />
      <TextArea {...form.field('note')} label={t('assetLife.note')} />
    </VendorDialog>
  );
}

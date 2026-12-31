import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { AssetPicker, DepartmentPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { OrderPicker } from '../purchasing/OrderPicker';
import { SiteSelector } from '../purchasing/SiteSelector';
import { VendorPicker } from '../purchasing/VendorPicker';
import { CostDialog } from './CostDialog';
import { ENTERED_KINDS, useCostChanges } from './costs';

const OUTSIDE = 'OutsideService';

/** Whoever has one of these sees orders of the site. */
const ORDER_RIGHTS = ['ManagePurchases', 'ApprovePurchases', 'ReceiveStock'] as const;

/** A cost that neither the recorded time nor the stock knows. */
export function NewCostDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const numbers = useNumbers();
  const { add } = useCostChanges();
  const [asset, setAsset] = useState<Entry | null>(null);
  const [department, setDepartment] = useState<Entry | null>(null);
  const [vendor, setVendor] = useState<Entry | null>(null);
  const form = useForm({
    initial: {
      facilityId: '', kind: '', costOn: '', amount: '', currency: '', description: '', assetId: '', departmentId: '', vendorId: '',
      purchaseOrderId: '',
    },
    required: ['facilityId', 'kind', 'costOn', 'amount', 'currency', 'description'],
    submit: async (values) => {
      numbers.check(['amount']);
      numbers.check(['costOn'], 'invalid');
      await add({
        facilityId: values.facilityId,
        kind: values.kind === OUTSIDE ? OUTSIDE : 'Other',
        costOn: values.costOn,
        amount: Number(values.amount),
        currency: values.currency.trim().toUpperCase(),
        description: values.description.trim(),
        assetId: values.assetId || null,
        departmentId: values.departmentId || null,
        vendorId: values.vendorId || null,
        ...(values.purchaseOrderId && { purchaseOrderId: values.purchaseOrderId }),
      });
      onClose();
    },
  });
  const { facilityId, kind } = form.values;
  const site = form.field('facilityId');
  const choose = (name: 'assetId' | 'departmentId' | 'vendorId', set: (entry: Entry | null) => void) => (next: Entry | null) => {
    set(next);
    form.set(name, next?.id ?? '');
  };
  const chooseAsset = choose('assetId', setAsset);
  const chooseVendor = choose('vendorId', setVendor);
  return (
    <CostDialog title={t('costs.add')} saveLabel={t('costs.add')} form={form} onClose={onClose}>
      <SiteSelector
        permissions={['ManageCosts']}
        field={{
          ...site,
          // An asset and an order belong to one site.
          onChange: (value) => {
            site.onChange(value);
            chooseAsset(null);
            form.set('purchaseOrderId', '');
          },
        }}
      />
      <Selector
        {...form.field('kind')}
        label={t('costs.kind')}
        description={t('costs.kindHelp')}
        placeholder={t('common.choose')}
        options={ENTERED_KINDS.map((value) => ({ value, label: t(`costs.kinds.${value}`) }))}
        onChange={(value) => {
          form.set('kind', value);
          if (value !== OUTSIDE) {
            chooseVendor(null);
          }
        }}
      />
      <DayInput label={t('costs.day')} input={form.field('costOn')} onEntryErrorChange={numbers.watch('costOn')} />
      <NumberField label={t('costs.amount')} field={form.field('amount')} numbers={numbers} />
      <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
      <TextArea {...form.field('description')} label={t('costs.description')} />
      {kind === OUTSIDE && isAllowedSomewhere(account, 'ViewVendors') && (
        <VendorPicker value={vendor} onChange={chooseVendor} status={form.field('vendorId').status} />
      )}
      {facilityId !== '' && isAllowedIn(account, 'ViewAssets', facilityId) && (
        <AssetPicker
          key={facilityId}
          site={facilityId}
          label={t('assets.asset')}
          placeholder={t('common.choose')}
          value={asset}
          onChange={chooseAsset}
          status={form.field('assetId').status}
        />
      )}
      {facilityId !== '' && ORDER_RIGHTS.some((right) => isAllowedIn(account, right, facilityId)) && (
        <OrderPicker
          key={`order ${facilityId}`}
          site={facilityId}
          label={t('costs.order')}
          description={t('costs.orderHelp')}
          field={form.field('purchaseOrderId')}
        />
      )}
      {isAllowedSomewhere(account, 'ViewTeams') && (
        <DepartmentPicker value={department} onChange={choose('departmentId', setDepartment)} status={form.field('departmentId').status} />
      )}
    </CostDialog>
  );
}

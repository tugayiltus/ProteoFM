import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { StockDialog } from './StockFields';
import { useStockChanges, type BinItem, type WarehouseItem } from './parts';

/** A store. It stays in its site. */
export function WarehouseDialog({ warehouse, onClose }: { warehouse: WarehouseItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree, error } = useLocationTree();
  const { addWarehouse, changeWarehouse } = useStockChanges();
  const [isActive, setIsActive] = useState(warehouse?.isActive ?? true);
  const form = useForm({
    initial: { facilityId: warehouse?.facilityId ?? '', code: warehouse?.code ?? '', name: warehouse?.name ?? '' },
    required: ['facilityId', 'code', 'name'],
    submit: async (values) => {
      const { facilityId } = values;
      const names = { code: values.code.trim(), name: values.name.trim() };
      await (warehouse
        ? changeWarehouse(warehouse.id, { ...names, isActive, version: warehouse.version })
        : addWarehouse({ ...names, facilityId }));
      onClose();
    },
  });
  const sites = (tree ?? []).filter((item) => item.kind === 'Facility' && item.isActive && isAllowedIn(account, 'ManageParts', item.id));
  return (
    <StockDialog
      title={t(warehouse ? 'warehouses.edit' : 'warehouses.add')}
      subtitle={warehouse?.facilityName}
      form={form}
      isChanged={isActive !== (warehouse?.isActive ?? true)}
      onClose={onClose}
    >
      {!warehouse && (
        <>
          <ProblemBanner error={error} />
          <Selector
            {...form.field('facilityId')}
            label={t('members.site')}
            placeholder={t('common.choose')}
            options={sites.map((item) => namedOption(t, item))}
            hasSearch
          />
        </>
      )}
      <TextInput {...form.field('code')} label={t('locations.code')} />
      <TextInput {...form.field('name')} label={t('locations.name')} />
      {warehouse && <CheckboxInput label={t('assets.active')} description={t('warehouses.activeHelp')} value={isActive} onChange={setIsActive} />}
    </StockDialog>
  );
}

/** A shelf, a drawer or a place on the floor of a store. */
export function BinDialog({ warehouseId, bin, onClose }: { warehouseId: string; bin: BinItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const { addBin, changeBin } = useStockChanges();
  const [isActive, setIsActive] = useState(bin?.isActive ?? true);
  const form = useForm({
    initial: { code: bin?.code ?? '' },
    required: ['code'],
    submit: async (values) => {
      const code = values.code.trim();
      await (bin ? changeBin(bin, { code, isActive, version: bin.version }) : addBin(warehouseId, { code }));
      onClose();
    },
  });
  return (
    <StockDialog
      title={t(bin ? 'warehouses.editBin' : 'warehouses.addBin')}
      form={form}
      isChanged={isActive !== (bin?.isActive ?? true)}
      onClose={onClose}
    >
      <TextInput {...form.field('code')} label={t('locations.code')} />
      {bin && <CheckboxInput label={t('assets.active')} description={t('warehouses.activeHelp')} value={isActive} onChange={setIsActive} />}
    </StockDialog>
  );
}

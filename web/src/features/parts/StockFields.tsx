import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useId, useMemo, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn, type Permission } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId } from '../assets/assets';
import { partEntry, useAllWarehouses, useBins, useRefreshStock, type PartEntry, type WarehouseItem } from './parts';
import type { Numbers } from './useNumbers';

type Field = ReturnType<Form<string>['field']>;

/** Without limits here: the field would change a number out of range by itself, and the server says what is allowed. */
export function NumberField({ label, description, field, numbers, units, isInteger = false }: {
  label: string; description?: string; field: Field; numbers: Numbers; units?: string | undefined; isInteger?: boolean;
}) {
  const { value, onChange, ...rest } = field;
  return (
    <NumberInput
      {...rest}
      label={label}
      {...(description && { description })}
      {...(units && { units })}
      value={value === '' ? null : Number(value)}
      onChange={(next: number | null | undefined) => onChange(next?.toString() ?? '')}
      onEntryErrorChange={numbers.watch(field.htmlName)}
      isIntegerOnly={isInteger}
      hasClear
    />
  );
}

/** Finds a part that is in use, by its name, SKU, barcode or the code of its supplier. */
export function PartPicker({ value, onChange, status, exceptId, isRequired = true }: {
  value: PartEntry | null; onChange: (part: PartEntry | null) => void; status: Field['status']; exceptId?: string;
  /** A list can be narrowed to a part, but need not be. */
  isRequired?: boolean;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), isActive: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/parts', { params: { path: { orgId }, query } }));
    return items.filter(({ id }) => id !== exceptId).map(partEntry);
  }, [orgId, exceptId]);
  return (
    <RecordPicker<PartEntry>
      label={t('parts.part')}
      placeholder={t('parts.find')}
      none={t('parts.none')}
      find={find}
      value={value}
      onChange={onChange}
      status={status}
      isRequired={isRequired}
    />
  );
}

/** The stores in use where the person has this right. */
function useOpenWarehouses(permission: Permission) {
  const account = useSignedIn();
  const { data, error } = useAllWarehouses();
  return { error, warehouses: (data ?? []).filter(({ isActive, facilityId }) => isActive && isAllowedIn(account, permission, facilityId)) };
}

export const warehouseOption = ({ id, code, name, facilityName }: WarehouseItem) => ({ value: id, label: `${code} · ${name}, ${facilityName}` });

/** One bin of one store. Bins belong to their store, so another store asks for the bin again. */
export function BinFields({ permission, warehouse, bin, exceptId }: {
  permission: Permission; warehouse: Field; bin: Field;
  /** The bin that is no choice, because the stock lies there already. */
  exceptId?: string;
}) {
  const { t } = useTranslation();
  const { warehouses, error } = useOpenWarehouses(permission);
  const bins = useBins(warehouse.value);
  return (
    <>
      <ProblemBanner error={error ?? bins.error} />
      <Selector
        {...warehouse}
        label={t('warehouses.warehouse')}
        placeholder={t('common.choose')}
        options={warehouses.map(warehouseOption)}
        onChange={(value) => {
          warehouse.onChange(value);
          bin.onChange('');
        }}
        hasSearch
      />
      <Selector
        {...bin}
        label={t('warehouses.bin')}
        placeholder={t('common.choose')}
        options={(bins.data ?? []).filter(({ id, isActive }) => isActive && id !== exceptId).map(({ id, code }) => ({ value: id, label: code }))}
        isDisabled={warehouse.value === ''}
        hasSearch
      />
    </>
  );
}

/** A dialog that sends one change of the stock. */
export function StockDialog({ title, subtitle, saveLabel, form, isChanged = false, onClose, children }: {
  title: string; subtitle?: string | undefined; saveLabel?: string;
  form: Pick<Form<string>, 'error' | 'isUnsaved' | 'isPending' | 'formProps'>;
  /** Whether something outside the form was changed. */
  isChanged?: boolean;
  onClose: () => void; children: ReactNode;
}) {
  const formId = useId();
  const refresh = useRefreshStock();
  return (
    <EditDialog
      title={title}
      {...(subtitle && { subtitle })}
      {...(saveLabel && { saveLabel })}
      error={form.error}
      isUnsaved={form.isUnsaved || (isChanged && !form.isPending)}
      isSaving={form.isPending}
      form={formId}
      // What the dialog showed is old. The person opens it again with what the server says now.
      onReload={() => {
        void refresh();
        onClose();
      }}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}><VStack gap={4}>{children}</VStack></form>
    </EditDialog>
  );
}

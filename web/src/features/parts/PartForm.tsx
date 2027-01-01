import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { oneOf } from '../assets/assets';
import { CurrencyField } from './CurrencyField';
import { NumberField } from './StockFields';
import { PART_UNITS, type PartContent, type PartItem } from './parts';
import { refused, useNumbers } from './useNumbers';

const MAX_PROPERTIES = 50;
const AMOUNTS = ['minimumStock', 'maximumStock', 'reorderPoint'] as const;
const NUMBERS = [...AMOUNTS, 'leadTimeDays', 'unitCost'] as const;

const orNull = (text: string | undefined) => text?.trim() || null;
const numberOrNull = (text: string | undefined) => (text ? Number(text) : null);
const nameField = (row: number) => `name ${row}`;
const valueField = (row: number) => `value ${row}`;

/** What is known about a part. Its stock is not here: only movements change it. */
export function PartForm({ edited, onSave, onReload }: {
  edited?: PartItem; onSave: (content: PartContent & { isActive: boolean }) => Promise<unknown>; onReload?: () => void;
}) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const first = edited?.properties ?? [];
  const [rows, setRows] = useState(() => first.map((_property, index) => index));
  const nextRow = useRef(first.length);
  const addButton = useRef<HTMLButtonElement>(null);
  const [isActive, setIsActive] = useState(edited?.isActive ?? true);
  const form = useForm<string>({
    initial: {
      sku: edited?.sku ?? '',
      name: edited?.name ?? '',
      unit: edited?.unit ?? 'Piece',
      category: edited?.category ?? '',
      barcode: edited?.barcode ?? '',
      supplierName: edited?.supplierName ?? '',
      supplierCode: edited?.supplierCode ?? '',
      leadTimeDays: edited?.leadTimeDays?.toString() ?? '',
      minimumStock: edited?.minimumStock?.toString() ?? '',
      maximumStock: edited?.maximumStock?.toString() ?? '',
      reorderPoint: edited?.reorderPoint?.toString() ?? '',
      unitCost: edited?.unitCost?.toString() ?? '',
      currency: edited?.currency ?? '',
      ...Object.fromEntries(first.flatMap(({ name, value }, row) => [[nameField(row), name], [valueField(row), value]])),
    },
    // An order needs a target, and a price needs its currency.
    required: ({ reorderPoint, unitCost, currency }) => [
      'sku', 'name', 'unit', ...rows.flatMap((row) => [nameField(row), valueField(row)]),
      ...(reorderPoint ? ['maximumStock'] : []), ...(unitCost ? ['currency'] : []), ...(currency ? ['unitCost'] : []),
    ],
    serverNames: Object.fromEntries(rows.flatMap((row, index) => [
      [nameField(row), `properties.${index}.name`], [valueField(row), `properties.${index}.value`],
    ])),
    submit: async (values) => {
      numbers.check(NUMBERS);
      const properties = rows.map((row) => ({ name: values[nameField(row)]?.trim() ?? '', value: values[valueField(row)]?.trim() ?? '' }));
      const names = properties.map(({ name }) => name.toLocaleUpperCase());
      const double = names.findIndex((name, index) => names.indexOf(name) < index);
      if (double >= 0) {
        throw refused({ [`properties.${double}.name`]: ['part.property_double'] });
      }

      await numbers.explain(AMOUNTS, () => onSave({
        sku: values.sku?.trim() ?? '',
        name: values.name?.trim() ?? '',
        unit: oneOf(PART_UNITS, values.unit ?? null) ?? 'Piece',
        category: orNull(values.category),
        barcode: orNull(values.barcode),
        properties,
        supplierName: orNull(values.supplierName),
        supplierCode: orNull(values.supplierCode),
        leadTimeDays: numberOrNull(values.leadTimeDays),
        minimumStock: numberOrNull(values.minimumStock),
        maximumStock: numberOrNull(values.maximumStock),
        reorderPoint: numberOrNull(values.reorderPoint),
        unitCost: numberOrNull(values.unitCost),
        currency: orNull(values.currency)?.toUpperCase() ?? null,
        isActive,
      }));
    },
  });
  const unit = oneOf(PART_UNITS, form.values.unit ?? null) ?? 'Piece';
  const addRow = () => {
    setRows((current) => [...current, nextRow.current]);
    nextRow.current += 1;
  };
  const removeRow = (row: number) => {
    setRows((current) => current.filter((other) => other !== row));
    form.set(nameField(row), '');
    form.set(valueField(row), '');
    // The button to take a property away goes with it.
    addButton.current?.focus();
  };
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved || (!form.isPending && isActive !== (edited?.isActive ?? true))} />
      <ProblemBanner
        error={form.error}
        endContent={onReload && isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('parts.part')} help={t('parts.partHelp')}>
            <TextInput {...form.field('sku')} label={t('parts.sku')} description={t('parts.skuHelp')} />
            <TextInput {...form.field('name')} label={t('locations.name')} />
            <Selector
              {...form.field('unit')}
              label={t('parts.unit')}
              options={PART_UNITS.map((value) => ({ value, label: t(`parts.units.${value}`) }))}
            />
            <TextInput {...form.field('category')} label={t('parts.category')} />
            <TextInput {...form.field('barcode')} label={t('parts.barcode')} description={t('parts.barcodeHelp')} />
            {edited && <CheckboxInput label={t('assets.active')} value={isActive} onChange={setIsActive} />}
          </SettingsGroup>
          <SettingsGroup title={t('parts.properties')} help={t('parts.propertiesHelp')}>
            {rows.map((row, index) => (
              <VStack key={row} gap={2}>
                <TextInput {...form.field(nameField(row))} label={t('parts.propertyName', { number: index + 1 })} />
                <TextInput {...form.field(valueField(row))} label={t('parts.propertyValue', { number: index + 1 })} />
                <HStack><Button label={t('parts.removeProperty', { number: index + 1 })} variant="ghost" onClick={() => removeRow(row)} /></HStack>
              </VStack>
            ))}
            <HStack><Button ref={addButton} label={t('parts.addProperty')} isDisabled={rows.length >= MAX_PROPERTIES} onClick={addRow} /></HStack>
          </SettingsGroup>
          <SettingsGroup title={t('parts.purchase')} help={t('parts.purchaseHelp')}>
            <TextInput {...form.field('supplierName')} label={t('parts.supplier')} />
            <TextInput {...form.field('supplierCode')} label={t('parts.supplierCode')} />
            <NumberField label={t('parts.leadTime')} field={form.field('leadTimeDays')} numbers={numbers} units={t('join.days')} isInteger />
            <NumberField label={t('parts.unitCost')} field={form.field('unitCost')} numbers={numbers} />
            <CurrencyField field={form.field('currency')} />
          </SettingsGroup>
          <SettingsGroup title={t('parts.levels')} help={t('parts.levelsHelp')}>
            {AMOUNTS.map((name) => (
              <NumberField
                key={name}
                label={t(`parts.${name}`)}
                description={t(`parts.${name}Help`)}
                field={form.field(name)}
                numbers={numbers}
                units={t(`parts.unitShort.${unit}`)}
              />
            ))}
          </SettingsGroup>
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}

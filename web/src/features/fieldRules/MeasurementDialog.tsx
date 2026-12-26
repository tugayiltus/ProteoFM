import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf } from '../assets/assets';
import { useRefreshWorkOrders } from '../workOrders/workOrders';
import { useRecordCondition, type FieldConditionItem } from './conditions';
import { UNITS_OF, useDetailOf, type MeasuredQuantity } from './fieldRules';

interface Props { workId: string; condition: FieldConditionItem; quantity: MeasuredQuantity; onClose: () => void }

/** Takes the final value. The unit is chosen by the person who reads the instrument, so nothing is filled in for it. */
export function MeasurementDialog({ workId, condition, quantity, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const { prove } = useRecordCondition(workId, condition.id);
  const detail = useDetailOf()(condition);
  const units = UNITS_OF[quantity];
  const form = useForm({
    initial: { value: '', unit: '' },
    required: ['value', 'unit'],
    submit: async ({ value, unit }) => {
      await prove({ value: Number(value), unit: oneOf(units, unit) ?? null });
      onClose();
    },
  });
  const { value, ...valueField } = form.field('value');
  return (
    <EditDialog
      title={t('fieldRules.enterMeasurement')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {detail && <Text>{detail}</Text>}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <NumberInput
            {...valueField}
            label={t(`fieldRules.quantity.${quantity}`)}
            value={value === '' ? null : Number(value)}
            onChange={(next) => form.set('value', next?.toString() ?? '')}
            // The field keeps a text that is no number to itself. The value before it must not be sent then.
            onEntryErrorChange={(error) => error !== null && form.set('value', '')}
            step={null}
          />
          <Selector
            {...form.field('unit')}
            label={t('fieldRules.unitShown')}
            description={t('fieldRules.unitShownHelp')}
            placeholder={t('common.choose')}
            options={units.map((unit) => ({ value: unit, label: t(`fieldRules.unit.${unit}`) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}

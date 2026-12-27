import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf } from '../assets/assets';
import { NumberField, TimeField } from '../meters/MeterInputs';
import { useMeterFields } from '../meters/useMeterFields';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { LIMIT_OPERATORS, useMeasurementChanges, usesLower, usesUpper, type MeasurementDetails } from './measurements';

const YES = 'yes';
const operatorOf = (text: string) => oneOf(LIMIT_OPERATORS, text) ?? 'Outside';

/** Adds a version of the limits. It starts with the values of the present one. */
export function LimitDialog({ details, onClose }: { details: MeasurementDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const fields = useMeterFields();
  const { measurement: { id, name, unit }, limit } = details;
  const { addLimit, refresh } = useMeasurementChanges(id);
  const form = useForm({
    initial: {
      operator: limit?.operator ?? 'Outside',
      lower: limit?.lower?.toString() ?? '',
      upper: limit?.upper?.toString() ?? '',
      validFrom: fields.now,
      makesWork: limit && !limit.makesWork ? '' : YES,
      title: limit?.title ?? '',
      priority: limit?.priority ?? 'High',
    },
    required: ({ operator, makesWork }) => [
      'operator', 'validFrom',
      ...(usesLower(operatorOf(operator)) ? ['lower' as const] : []),
      ...(usesUpper(operatorOf(operator)) ? ['upper' as const] : []),
      ...(makesWork ? ['title' as const, 'priority' as const] : []),
    ],
    submit: async (values) => {
      const operator = operatorOf(values.operator);
      const [hasLower, hasUpper] = [usesLower(operator), usesUpper(operator)];
      const makesWork = values.makesWork === YES;
      fields.check([...(hasLower ? ['lower'] : []), ...(hasUpper ? ['upper'] : []), 'validFrom']);
      await addLimit({
        // Without a time the server takes its own, so a clock that is wrong or stands still does no harm.
        validFrom: values.validFrom === fields.now ? null : fields.instantFrom('validFrom', values.validFrom),
        operator,
        lower: hasLower ? Number(values.lower) : null,
        upper: hasUpper ? Number(values.upper) : null,
        makesWork,
        title: makesWork ? values.title.trim() : null,
        priority: makesWork ? oneOf(PRIORITIES, values.priority) : null,
      });
      onClose();
    },
  });
  const operator = operatorOf(form.values.operator);
  return (
    <EditDialog
      title={t('measurements.newLimit')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('operator')}
            label={t('measurements.outsideWhen')}
            options={LIMIT_OPERATORS.map((value) => ({ value, label: t(`measurements.operator.${value}`) }))}
          />
          {usesLower(operator) && (
            <NumberField name="lower" label={t('measurements.lower')} units={unit} field={form.field('lower')} fields={fields} />
          )}
          {usesUpper(operator) && (
            <NumberField name="upper" label={t('measurements.upper')} units={unit} field={form.field('upper')} fields={fields} />
          )}
          <TimeField
            name="validFrom"
            label={t('measurements.validFrom')}
            description={t('measurements.validFromHelp', { zone: fields.timeZone })}
            field={form.field('validFrom')}
            fields={fields}
          />
          <CheckboxInput
            label={t('measurements.makesWork')}
            description={t('measurements.makesWorkHelp')}
            value={form.values.makesWork === YES}
            onChange={(value) => form.set('makesWork', value ? YES : '')}
          />
          {form.values.makesWork === YES && (
            <>
              <TextInput {...form.field('title')} label={t('requests.subject')} />
              <Selector
                {...form.field('priority')}
                label={t('requestCategories.priority')}
                options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
              />
            </>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}

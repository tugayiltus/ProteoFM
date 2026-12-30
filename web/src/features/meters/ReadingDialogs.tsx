import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useStatusName } from '../workOrders/useStatusName';
import { NumberField, TimeField } from './MeterInputs';
import { openWorkOf, useMeterChanges, type MeterDetails, type MeterLine, type MeterWork } from './meters';
import { useAmounts } from './useAmounts';
import { useMeterFields } from './useMeterFields';

interface Props { meter: MeterDetails; onClose: () => void }

interface EntryProps {
  /** What is read: a meter or a measurement. */
  subject: { name: string; unit: string; present: { value: number } | null };
  /** The open work during which it can be read. */
  work: readonly MeterWork[];
  workHelp: string;
  valueHelp?: string;
  record: (reading: { value: number; unit: string; observedAt: string | null; workOrderId: string | null }) => Promise<unknown>;
  onReload: () => void;
  onClose: () => void;
}

/** Writes down what an instrument shows. A reading that comes late keeps its own time. */
export function ReadingEntry({ subject: { name, unit, present }, work, workHelp, valueHelp, record, onReload, onClose }: EntryProps) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const formId = useId();
  const amount = useAmounts();
  const fields = useMeterFields();
  const form = useForm({
    initial: { value: '', observedAt: fields.now, workOrderId: '' },
    required: ['value', 'observedAt'],
    submit: async ({ value, observedAt, workOrderId }) => {
      fields.check(['value', 'observedAt']);
      await record({
        value: Number(value),
        unit,
        // Without a time the server takes its own, so a clock that is wrong or stands still does no harm.
        observedAt: observedAt === fields.now ? null : fields.instantFrom('observedAt', observedAt),
        workOrderId: workOrderId || null,
      });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('meters.record')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={onReload}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {present && <Text>{t('meters.presentIs', { value: amount(present.value, unit) })}</Text>}
          <NumberField
            name="value"
            label={t('meters.value')}
            {...(valueHelp && { description: valueHelp })}
            units={unit}
            field={form.field('value')}
            fields={fields}
          />
          <TimeField
            name="observedAt"
            label={t('meters.readAt')}
            description={t('workOrders.dueHelp', { zone: fields.timeZone })}
            field={form.field('observedAt')}
            fields={fields}
          />
          {work.length > 0 && (
            <Selector
              {...form.field('workOrderId')}
              label={t('meters.duringWork')}
              description={workHelp}
              placeholder={t('meters.withoutWork')}
              options={work.map(({ id, number, status }) => ({ value: id, label: `${number} · ${statusName(status)}` }))}
              value={form.values.workOrderId || null}
              onChange={(value) => form.set('workOrderId', value ?? '')}
              hasClear
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}

/** Writes down what a meter shows. */
export function RecordDialog({ meter: details, onClose }: Props) {
  const { t } = useTranslation();
  const { meter } = details;
  const { record, refresh } = useMeterChanges(meter.id);
  return (
    <ReadingEntry
      subject={meter}
      work={openWorkOf(details)}
      workHelp={t('meters.duringWorkHelp')}
      record={record}
      onReload={() => void refresh()}
      onClose={onClose}
    />
  );
}

/** Puts another value in the place of a wrong one. Both stay in the history. */
export function CorrectDialog({ meter: { meter }, line, onClose }: Props & { line: MeterLine }) {
  const { t } = useTranslation();
  const formId = useId();
  const amount = useAmounts();
  const fields = useMeterFields();
  const { correct, refresh } = useMeterChanges(meter.id);
  const form = useForm({
    initial: { value: '', reason: '' },
    required: ['value', 'reason'],
    submit: async ({ value, reason }) => {
      fields.check(['value']);
      await correct(line.id, { value: Number(value), reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('meters.correct')}
      subtitle={amount(line.value, meter.unit)}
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
          <NumberField name="value" label={t('meters.rightValue')} units={meter.unit} field={form.field('value')} fields={fields} />
          <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('meters.correctHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

/** Begins a new count, for example after the counter was replaced. */
export function ResetDialog({ meter: { meter, version }, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const fields = useMeterFields();
  const { reset, refresh } = useMeterChanges(meter.id);
  const form = useForm({
    initial: { value: '0', observedAt: fields.now, reason: '' },
    required: ['value', 'observedAt', 'reason'],
    submit: async ({ value, observedAt, reason }) => {
      fields.check(['value', 'observedAt']);
      await reset({
        version,
        value: Number(value),
        observedAt: observedAt === fields.now ? null : fields.instantFrom('observedAt', observedAt),
        reason: reason.trim(),
      });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('meters.reset')}
      subtitle={meter.name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('meters.reset')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <NumberField name="value" label={t('meters.newStart')} units={meter.unit} field={form.field('value')} fields={fields} />
          <TimeField
            name="observedAt"
            label={t('meters.resetAt')}
            description={t('workOrders.dueHelp', { zone: fields.timeZone })}
            field={form.field('observedAt')}
            fields={fields}
          />
          <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('meters.resetHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

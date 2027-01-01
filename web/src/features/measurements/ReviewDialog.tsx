import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { useAmounts } from '../meters/useAmounts';
import { useMeasurementChanges, type MeasurementItem, type MeasurementReading } from './measurements';

/** Lets a reading count that waits, or keeps it in the history only. */
export function ReviewDialog({ measurement: { id, unit }, reading, isAccepted, onClose }: {
  measurement: MeasurementItem; reading: MeasurementReading; isAccepted: boolean; onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const amount = useAmounts();
  const { dateTime } = useDates();
  const { review, refresh } = useMeasurementChanges(id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await review(reading.id, { isAccepted, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(isAccepted ? 'measurements.accept' : 'measurements.refuse')}
      subtitle={`${amount(reading.value, unit)}, ${dateTime(reading.observedAt)}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(isAccepted ? 'measurements.accept' : 'measurements.refuse')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t(isAccepted ? 'measurements.acceptHelp' : 'measurements.refuseHelp')}</Text>
          <TextArea {...form.field('reason')} label={t('measurements.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

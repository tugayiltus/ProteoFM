import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { TimeField } from '../meters/MeterInputs';
import { useMeterFields } from '../meters/useMeterFields';
import { useChannelChanges, usePlaceName, type ChannelDetails } from './channels';

/** Writes down that a sensor left its machine. The values until then stay there. */
export function RemoveDialog({ details: { channel, version }, onClose }: { details: ChannelDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const placeName = usePlaceName();
  const fields = useMeterFields();
  const { remove, refresh } = useChannelChanges(channel.id);
  const form = useForm({
    initial: { removedAt: fields.now, reason: '' },
    required: ['removedAt', 'reason'],
    submit: async ({ removedAt, reason }) => {
      fields.check(['removedAt']);
      await remove({ version, removedAt: fields.instantFrom('removedAt', removedAt), reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('channels.remove')}
      subtitle={`${channel.name}, ${channel.meter.name}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('channels.remove')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('channels.removeHelp', { place: placeName(channel.meter) })}</Text>
          <TimeField
            name="removedAt"
            label={t('channels.removedAt')}
            description={t('workOrders.dueHelp', { zone: fields.timeZone })}
            field={form.field('removedAt')}
            fields={fields}
          />
          <TextArea {...form.field('reason')} label={t('measurements.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

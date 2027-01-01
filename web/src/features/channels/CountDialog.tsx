import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useChannelChanges, type ChannelDetails } from './channels';

/** Lets another channel count for the meter. The history keeps the reason. */
export function CountDialog({ details: { channel, version }, onClose }: { details: ChannelDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { count, refresh } = useChannelChanges(channel.id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await count({ version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('channels.letCount')}
      subtitle={`${channel.name}, ${channel.meter.name}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('channels.letCount')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('channels.letCountHelp')}</Text>
          <TextArea {...form.field('reason')} label={t('measurements.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

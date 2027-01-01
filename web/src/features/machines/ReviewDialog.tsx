import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useReviewEvent, type MachineEventItem } from './machines';

/** Says what somebody found out about a message that the server could not place. */
export function ReviewDialog({ event, onClose }: { event: MachineEventItem; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { review, refresh } = useReviewEvent(event.id);
  const form = useForm({
    initial: { note: '' },
    required: ['note'],
    submit: async ({ note }) => {
      await review({ version: event.version, note: note.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('machines.markReviewed')}
      subtitle={`${event.code}, ${event.device}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('machines.markReviewed')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {event.review && (
            <VStack gap={1}>
              <Text>{t(`machines.reviews.${event.review}`)}</Text>
              <Text>{t(`machines.next.${event.review}`)}</Text>
            </VStack>
          )}
          <Text>{t('machines.reviewHelp')}</Text>
          <TextArea {...form.field('note')} label={t('fieldWork.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

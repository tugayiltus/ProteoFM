import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshHolds, useSendHold } from './holds';

/** Somebody confirms that the batch stands apart, and where. */
export function IsolationDialog({ id, batch, onClose }: { id: string; batch: string; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshHolds();
  const send = useSendHold();
  const form = useForm({
    initial: { place: '', note: '' },
    required: ['place'],
    submit: async ({ place, note }) => {
      const body = { place: place.trim(), note: note.trim() || null };
      await send([orgId, id, 'confirm-isolation', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/quality-holds/{id}/confirm-isolation', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('qualityHolds.confirm')}
      subtitle={batch}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('qualityHolds.saveIsolation')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('place')} label={t('qualityHolds.where')} description={t('qualityHolds.whereHelp')} />
          <TextArea {...form.field('note')} label={t('fieldWork.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

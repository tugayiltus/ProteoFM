import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshSuggestions, type SuggestionItem } from './suggestions';

/** Ends a suggestion without any work. The reason stays with it. */
export function RejectDialog({ item, onClose }: { item: SuggestionItem; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshSuggestions();
  const formId = useId();
  const [{ id, version }] = useState(item);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await sendOnce([orgId, 'suggestion-reject', id, body], async (headers) => {
        await unwrap(api.POST('/api/v1/orgs/{orgId}/suggestions/{id}/reject', { params: { path: { orgId, id } }, headers, body }));
      });
      await refresh();
      onClose();
    },
  });
  const close = () => {
    if (form.error) {
      void refresh();
    }

    onClose();
  };
  return (
    <EditDialog
      title={t('suggestions.reject')} subtitle={t('suggestions.rejectHelp')} error={form.error} isUnsaved={form.isUnsaved}
      isSaving={form.isPending} saveLabel={t('suggestions.reject')} form={formId} onReload={() => void refresh()} onClose={close}
    >
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} />
      </form>
    </EditDialog>
  );
}

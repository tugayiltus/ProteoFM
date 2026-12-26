import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useInspectionChanges, type InspectionDetails } from './inspections';

/** Ends an open inspection without a result. The reason stands on its page from then on. */
export function CancelInspectionDialog({ inspection, onClose }: { inspection: InspectionDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { id, version, item } = inspection;
  const { orgId, read, send } = useInspectionChanges(id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await send(['cancel', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/inspections/{id}/cancel', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('inspections.cancel')}
      subtitle={item.procedure.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('inspections.cancel')}
      form={formId}
      onReload={() => void read()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('inspections.cancelHelp')} />
      </form>
    </EditDialog>
  );
}

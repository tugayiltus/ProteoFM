import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Ends a work order for good. The reason stands on its page from then on. */
export function CancelDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId(), id: workOrder.id };
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version: workOrder.version, reason: reason.trim() };
      await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/cancel', { params: { path }, body }));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('workOrders.cancel')}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workOrders.cancel')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('workOrders.cancelHelp')} />
      </form>
    </EditDialog>
  );
}

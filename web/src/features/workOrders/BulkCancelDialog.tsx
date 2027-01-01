import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import type { BulkDialogProps } from './useBulk';
import { useRefreshWorkOrders } from './workOrders';

/** Ends several records for good. Each of them keeps the reason. */
export function BulkCancelDialog({ chosen, onDone, onClose }: BulkDialogProps) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId() };
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { items: chosen.map(({ id, version }) => ({ id, version })), reason: reason.trim() };
      onDone(await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/bulk/cancel', { params: { path }, body })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('workOrders.cancel')}
      subtitle={t('workOrders.selected', { count: chosen.length })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workOrders.cancel')}
      isDestructive
      cancelLabel={t('workOrders.keep')}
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

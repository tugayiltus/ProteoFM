import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Ends a work order for good. The reason stands on its page from then on. */
export function CancelDialog({ workOrder, onDone, onClose }: {
  workOrder: WorkOrderDetails;
  /** Hears that the work is cancelled, before the dialog closes. */
  onDone?: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const orgId = useOrgId();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [{ id, title, version }] = useState(workOrder);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await send([orgId, id, 'cancel', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/cancel', { params: { path: { orgId, id } }, body, headers }))
      ));
      onDone?.();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('workOrders.cancel')}
      subtitle={title}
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
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('workOrders.cancelHelp')} />
      </form>
    </EditDialog>
  );
}

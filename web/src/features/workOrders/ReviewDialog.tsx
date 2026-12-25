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

const ADDRESSES = {
  return: '/api/v1/orgs/{orgId}/work-orders/{id}/return',
  reopen: '/api/v1/orgs/{orgId}/work-orders/{id}/reopen',
} as const;

interface Props { workOrder: WorkOrderDetails; step: keyof typeof ADDRESSES; onClose: () => void }

/** Gives finished work back to the technician. The reason tells what is missing. */
export function ReviewDialog({ workOrder: { id, title, version: shownVersion }, step, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(shownVersion);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await send([orgId, id, step, body], (headers) => unwrap(api.POST(ADDRESSES[step], { params: { path: { orgId, id } }, body, headers })));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(`fieldWork.${step}`)}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(`fieldWork.${step}`)}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('fieldWork.returnHelp')} />
      </form>
    </EditDialog>
  );
}

import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import { HOLD_REASONS } from '../sla/policies';
import { useSendWork } from '../workOrders/fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';

/** Pauses the work. "Other reason" says nothing by itself, so it needs a note. */
export function HoldDialog({ workOrder: { id, title, version: shownVersion }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(shownVersion);
  const form = useForm({
    initial: { reason: '', note: '' },
    required: ({ reason }) => (reason === 'Other' ? ['reason', 'note'] : ['reason']),
    submit: async ({ reason, note }) => {
      const body = { version, reason: oneOf(HOLD_REASONS, reason) ?? 'Other', note: note.trim() || null };
      await send([orgId, id, 'hold', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/hold', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('fieldWork.hold')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('fieldWork.hold')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('reason')}
            label={t('approvals.reason')}
            placeholder={t('common.choose')}
            options={HOLD_REASONS.map((value) => ({ value, label: t(`holdReason.${value}`) }))}
          />
          <TextArea {...form.field('note')} label={t('fieldWork.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

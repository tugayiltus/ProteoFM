import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { useSendWork } from './fulfilment';
import type { SupportRequestItem } from './support';
import { useFindTargets } from './useFindTargets';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

interface Props { workOrder: WorkOrderDetails; request: SupportRequestItem; decision: 'approve' | 'refuse'; onClose: () => void }

/** The answer of a planner. Only an approved handover gives the work to somebody else, and it needs to know to whom. */
export function SupportDecisionDialog({ workOrder, request, decision, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const { findPeople } = useFindTargets(workOrder.facilityId);
  // A second try has to be the same request, also when the page behind has been read again.
  const [version] = useState(workOrder.version);
  const [person, setPerson] = useState<Entry | null>(null);
  const isApproval = decision === 'approve';
  const needsPerson = isApproval && request.kind === 'Handover';
  const path = { orgId, id: workOrder.id, requestId: request.id };
  const form = useForm({
    initial: { assigneeId: '', note: '' },
    required: [...(needsPerson ? ['assigneeId' as const] : []), ...(isApproval ? [] : ['note' as const])],
    submit: async ({ assigneeId, note }) => {
      const text = note.trim();
      if (isApproval) {
        const body = { version, assigneeId: assigneeId || null, note: text || null };
        await send([orgId, request.id, decision, body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/support-requests/{requestId}/approve', { params: { path }, body, headers }))
        ));
      } else {
        const body = { note: text };
        await send([orgId, request.id, decision, body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/support-requests/{requestId}/refuse', { params: { path }, body, headers }))
        ));
      }
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(`support.${decision}`)}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(`support.${decision}`)}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text color="secondary">{t(isApproval ? `support.approveHelp.${request.kind}` : 'support.refuseHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {needsPerson && (
            <RecordPicker
              label={t('support.newPerson')}
              placeholder={t('workOrders.findTechnician')}
              none={t('people.none')}
              find={findPeople}
              value={person}
              onChange={(next) => {
                setPerson(next);
                form.set('assigneeId', next?.id ?? '');
              }}
              status={form.field('assigneeId').status}
              isRequired
            />
          )}
          <TextArea {...form.field('note')} label={t('support.note')} description={t('support.noteHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

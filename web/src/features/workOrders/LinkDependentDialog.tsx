import { VStack } from '@astryxdesign/core/Stack';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { ReasonFields } from './ReasonFields';
import { useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

interface Props { workOrder: WorkOrderDetails; version: number; onClose: () => void }

/** Ties work that exists already to this one. The server refuses a circle and work that belongs to other work. */
export function LinkDependentDialog({ workOrder, version: shownVersion, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const [version] = useState(shownVersion);
  const [chosen, setChosen] = useState<Entry | null>(null);
  const { id, facilityId } = workOrder;
  const form = useForm({
    initial: { workOrderId: '', diagnosis: '', reason: '', isRequired: 'true' },
    required: ['workOrderId', 'diagnosis', 'reason'],
    submit: async ({ workOrderId, diagnosis, reason, isRequired }) => {
      const body = { version, workOrderId, diagnosis: diagnosis.trim(), reason: reason.trim(), isRequired: isRequired === 'true' };
      await send([orgId, id, 'link', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/dependents/link', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  const findWork = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId }, query } }));
    return items.filter((one) => one.id !== id).map((one) => ({ id: one.id, label: `${one.number} ${one.title}` }));
  }, [orgId, facilityId, id]);
  return (
    <EditDialog
      title={t('dependents.link')}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('dependents.link')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RecordPicker
            label={t('notifications.work')}
            placeholder={t('approvals.search')}
            none={t('workOrders.none')}
            find={findWork}
            value={chosen}
            onChange={(next) => {
              setChosen(next);
              form.set('workOrderId', next?.id ?? '');
            }}
            status={form.field('workOrderId').status}
            isRequired
          />
          <ReasonFields field={form.field} set={form.set} />
        </VStack>
      </form>
    </EditDialog>
  );
}

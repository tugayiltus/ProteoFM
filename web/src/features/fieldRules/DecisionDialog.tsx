import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useSendWork } from '../workOrders/fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';
import type { FieldConditionItem } from './conditions';

/** Accepts or refuses an uncertain place, or lets one condition go. */
export type Decision = 'accept' | 'refuse' | 'release';

interface Props { workOrder: WorkOrderDetails; condition: FieldConditionItem; decision: Decision; onClose: () => void }

/** A planner decides about one condition of the work. The reason stays with the work. */
export function DecisionDialog({ workOrder, condition: { id: conditionId, kind, place }, decision, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const { id } = workOrder;
  // The decision is about what the person saw when the dialog opened. A newer measurement is another one.
  const [{ version, checkId }] = useState({ version: workOrder.version, checkId: place?.id ?? '' });
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async (values) => {
      const reason = values.reason.trim();
      const params = { path: { orgId, id, conditionId } };
      await send([orgId, id, conditionId, decision, version, checkId, reason], (headers) => unwrap(decision === 'release'
        ? api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/field-conditions/{conditionId}/release', { params, body: { version, reason }, headers })
        : api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/field-conditions/{conditionId}/review', {
          params, body: { version, checkId, accept: decision === 'accept', reason }, headers,
        })));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(`fieldRules.decision.${decision}`)}
      subtitle={t(`fieldRules.kind.${kind}`)}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(`fieldRules.decision.${decision}`)}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t(`fieldRules.decisionHelp.${decision}`)}</Text>
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('fieldRules.reasonHelp')} />
      </form>
    </EditDialog>
  );
}

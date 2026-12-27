import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { TargetFields } from '../workOrders/TargetFields';
import { useSendWork } from '../workOrders/fulfilment';
import { useTarget } from '../workOrders/useTarget';
import { useRefreshWorkOrders, type WorkOrderDetails } from '../workOrders/workOrders';

/** Gives the work of a call to somebody else and says why. The reason stays as a comment of the work. */
export function ReassignDialog({ workOrder, onDone, onClose }: { workOrder: WorkOrderDetails; onDone: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [{ id, title, assignee, team, department, facilityId, version }] = useState(workOrder);
  const form = useForm({
    initial: { assigneeId: assignee?.id ?? '', teamId: team?.id ?? '', departmentId: department?.id ?? '', reason: '' },
    required: ['reason'],
    submit: async ({ assigneeId, teamId, departmentId, reason }) => {
      const body = {
        version, assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null, reason: reason.trim(),
      };
      await send([orgId, id, 'reassign', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/service-calls/{id}/reassign', { params: { path: { orgId, id } }, body, headers }))
      ));
      onDone();
      onClose();
    },
  });
  const target = useTarget(form.set, {
    person: assignee && { id: assignee.id, label: assignee.name },
    team: team && { id: team.id, label: team.name },
    department: department && { id: department.id, label: department.name },
  });
  return (
    <EditDialog
      title={t('fieldService.reassign')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('fieldService.reassign')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TargetFields target={target} field={form.field} site={facilityId} />
          <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('fieldService.reassignHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

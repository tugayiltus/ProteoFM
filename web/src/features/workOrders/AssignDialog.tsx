import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId, type Entry } from '../assets/assets';
import { TargetFields } from './TargetFields';
import { useTarget } from './useTarget';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Gives work to somebody else, to a queue or to nobody. */
export function AssignDialog({ workOrder, person, onClose }: {
  workOrder: WorkOrderDetails;
  /** Who is chosen at first when it is not the present person, or nobody. */
  person?: Entry | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId(), id: workOrder.id };
  const { assignee, team, department, facilityId, version } = workOrder;
  const chosen = person === undefined ? assignee && { id: assignee.id, label: assignee.name } : person;
  const form = useForm({
    initial: { assigneeId: chosen?.id ?? '', teamId: team?.id ?? '', departmentId: department?.id ?? '' },
    required: [],
    submit: async ({ assigneeId, teamId, departmentId }) => {
      const body = { version, assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null };
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/assignment', { params: { path }, body }));
      await refresh();
      onClose();
    },
  });
  const target = useTarget(form.set, {
    person: chosen,
    team: team && { id: team.id, label: team.name },
    department: department && { id: department.id, label: department.name },
  });
  return (
    <EditDialog
      title={t('workOrders.assign')}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <TargetFields target={target} field={form.field} site={facilityId} />
      </form>
    </EditDialog>
  );
}

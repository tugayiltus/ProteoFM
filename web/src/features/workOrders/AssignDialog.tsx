import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId, type Entry } from '../assets/assets';
import { TargetFields } from './TargetFields';
import { useSendWork } from './fulfilment';
import { useTarget } from './useTarget';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Gives work to somebody else, to a queue or to nobody. */
export function AssignDialog({ workOrder, person, onDone, onClose }: {
  workOrder: WorkOrderDetails;
  /** Who is chosen at first when it is not the present person, or nobody. */
  person?: Entry | null;
  /** Hears that the work is saved, before the dialog closes. */
  onDone?: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const orgId = useOrgId();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [{ id, title, assignee, team, department, facilityId, version }] = useState(workOrder);
  const chosen = person === undefined ? assignee && { id: assignee.id, label: assignee.name } : person;
  const form = useForm({
    initial: { assigneeId: chosen?.id ?? '', teamId: team?.id ?? '', departmentId: department?.id ?? '' },
    required: [],
    submit: async ({ assigneeId, teamId, departmentId }) => {
      const body = { version, assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null };
      await send([orgId, id, 'assign', body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/assignment', { params: { path: { orgId, id } }, body, headers }))
      ));
      onDone?.();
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
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workOrders.assign')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TargetFields target={target} field={form.field} site={facilityId} />
      </form>
    </EditDialog>
  );
}

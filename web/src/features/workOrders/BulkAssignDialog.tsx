import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { TargetFields } from './TargetFields';
import type { BulkDialogProps } from './useBulk';
import { useTarget } from './useTarget';
import { useRefreshWorkOrders } from './workOrders';

/** Gives several records of one site to the same person or queue. */
export function BulkAssignDialog({ chosen, site, onDone, onClose }: BulkDialogProps & { site: string }) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId() };
  const form = useForm({
    initial: { assigneeId: '', teamId: '', departmentId: '' },
    required: [],
    submit: async ({ assigneeId, teamId, departmentId }) => {
      const items = chosen.map(({ id, version }) => ({ id, version }));
      const body = { items, assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null };
      onDone(await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/bulk/assign', { params: { path }, body })));
      await refresh();
      onClose();
    },
  });
  const target = useTarget(form.set);
  return (
    <EditDialog
      title={t('workOrders.assign')}
      subtitle={t('workOrders.selected', { count: chosen.length })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <TargetFields target={target} field={form.field} site={site} />
      </form>
    </EditDialog>
  );
}

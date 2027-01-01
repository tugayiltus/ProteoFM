import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { TargetFields } from './TargetFields';
import type { BulkDialogProps } from './useBulk';
import { useTarget } from './useTarget';
import { useRefreshWorkOrders, type TargetName } from './workOrders';

const NOBODY: Record<TargetName, string> = { assigneeId: '', teamId: '', departmentId: '' };

/** Gives several records of one site to the same person or queue. Taking the work away from everybody is an action of its own. */
export function BulkAssignDialog({ chosen, site, onDone, onClose }: BulkDialogProps & { site: string }) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkOrders();
  const path = { orgId: useOrgId() };
  const count = chosen.length;
  const assign = async ({ assigneeId, teamId, departmentId }: Record<TargetName, string>) => {
    const items = chosen.map(({ id, version }) => ({ id, version }));
    const body = { items, assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null };
    onDone(await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/bulk/assign', { params: { path }, body })));
    await refresh();
    onClose();
  };
  const form = useForm({
    initial: NOBODY,
    // The server would take an empty choice as the order to remove everybody.
    required: ({ assigneeId, teamId, departmentId }) => (assigneeId || teamId || departmentId ? [] : ['assigneeId']),
    submit: assign,
  });
  const target = useTarget(form.set);
  return (
    <EditDialog
      title={t('workOrders.assign')}
      subtitle={t('workOrders.selected', { count })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workOrders.assign')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Text>{t('workOrders.replacesTarget', { count })}</Text>
      <form id={formId} {...form.formProps}>
        <TargetFields target={target} field={form.field} site={site} />
      </form>
      <VStack gap={2} hAlign="start">
        <ConfirmButton
          label={t('workOrders.unassign')}
          question={t('workOrders.unassignQuestion', { count })}
          onConfirm={() => assign(NOBODY)}
        />
      </VStack>
    </EditDialog>
  );
}

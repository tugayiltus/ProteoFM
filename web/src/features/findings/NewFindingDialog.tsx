import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { SEVERITIES, useRefreshFindings, useSendFinding } from './findings';

const FIRST_SEVERITY = 'Medium';

/** Records something that is wrong at the place of the work. */
export function NewFindingDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshFindings();
  const send = useSendFinding();
  const form = useForm({
    initial: { title: '', description: '', severity: FIRST_SEVERITY },
    required: ['title', 'severity'],
    submit: async ({ title, description, severity }) => {
      const body = {
        workOrderId: workOrder.id, title: title.trim(), description: description.trim() || null,
        severity: oneOf(SEVERITIES, severity) ?? FIRST_SEVERITY,
      };
      await send([orgId, 'finding', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/findings', { params: { path: { orgId } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('findings.report')}
      subtitle={workOrder.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('title')} label={t('findings.what')} />
          <TextArea {...form.field('description')} label={t('requests.description')} />
          <Selector
            {...form.field('severity')}
            label={t('findings.severity')}
            options={SEVERITIES.map((value) => ({ value, label: t(`assets.${value}`) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}

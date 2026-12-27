import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import { useSendWork } from './fulfilment';
import { SUPPORT_KINDS } from './support';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

/** Asks a planner for help or for somebody else. Nothing about the work changes until the planner decides. */
export function SupportDialog({ workOrder: { id, title }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const form = useForm({
    initial: { kind: 'Support', attempted: '', need: '' },
    required: ['kind', 'attempted', 'need'],
    submit: async ({ kind, attempted, need }) => {
      const body = { kind: oneOf(SUPPORT_KINDS, kind) ?? 'Support', attempted: attempted.trim(), need: need.trim() };
      await send([orgId, id, 'support', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/support-requests', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('support.ask')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('support.send')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text color="secondary">{t('support.askHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('kind')}
            label={t('support.kind')}
            options={SUPPORT_KINDS.map((value) => ({ value, label: t(`support.kinds.${value}`) }))}
          />
          <TextArea {...form.field('attempted')} label={t('support.attempted')} description={t('support.attemptedHelp')} />
          <TextArea {...form.field('need')} label={t('support.need')} description={t('support.needHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

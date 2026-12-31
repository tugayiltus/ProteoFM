import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import type { ProductionRecord } from './production';
import { useSendReliability } from './reliability';

/** Takes a wrong record out of the figures. It stays in the list with the reason. */
export function WithdrawDialog({ record, name, onClose }: { record: ProductionRecord; name: string; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const { send, refresh } = useSendReliability();
  // What the person saw stays the base, also when the list behind it is read again.
  const [{ id, version }] = useState(record);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await send([orgId, id, 'withdraw', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/production-records/{id}/withdraw', {
        params: { path: { orgId, id } }, body, headers,
      })));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('production.withdrawTitle')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('production.withdraw')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('production.withdrawHelp')}</Text>
          <TextArea {...form.field('reason')} label={t('production.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

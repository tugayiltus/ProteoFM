import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { limited } from '../procedures/textLimits';
import { VendorDialog } from '../vendors/VendorDialog';
import { manualLabel, useRefreshManuals, useSendManual, type ManualItem } from './manuals';

/** The longest reason that the server takes, in characters. */
const LONGEST_REASON = 1000;

/** Takes an edition out of force at once. It stays readable, and the reason stays with it. */
export function WithdrawDialog({ manual: shown, onClose }: { manual: ManualItem; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshManuals();
  const send = useSendManual();
  const [{ id, version }] = useState(shown);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      await send(['manual', orgId, id, 'withdraw', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/manuals/{id}/withdraw', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('manuals.withdraw')}
      subtitle={manualLabel(shown)}
      saveLabel={t('manuals.withdraw')}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      <TextArea {...limited(form.field('reason'), LONGEST_REASON)} label={t('approvals.reason')} description={t('manuals.withdrawHelp')} />
    </VendorDialog>
  );
}

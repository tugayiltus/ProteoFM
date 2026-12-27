import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { VendorDialog } from '../vendors/VendorDialog';
import { useRefreshAssets } from './assets';
import { useTransferSteps, type AssetTransferItem } from './transfers';

/** Ends a move that has not happened: one of the sites refuses it, or the old site cancels it. */
export function CloseTransferDialog({ transfer, step, onClose }: {
  transfer: AssetTransferItem; step: 'refuse' | 'cancel'; onClose: () => void;
}) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const steps = useTransferSteps();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await steps[step](transfer.id, { version: transfer.version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t(`transfers.${step}`)}
      subtitle={transfer.assetName}
      saveLabel={t(`transfers.${step}`)}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </VendorDialog>
  );
}

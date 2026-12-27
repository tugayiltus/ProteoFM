import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { VendorDialog } from '../vendors/VendorDialog';
import { useAssetLife } from './assetEvents';
import { useRefreshAssets, type AssetDetails } from './assets';

/** Puts a retired asset back into use at the place where it was. */
export function BackInUseDialog({ asset, onClose }: { asset: AssetDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const { putBack } = useAssetLife(asset.id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await putBack({ version: asset.version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('assetLife.putBack')}
      subtitle={asset.name}
      saveLabel={t('assetLife.putBack')}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      <Text color="secondary">{t('assetLife.putBackHelp')}</Text>
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </VendorDialog>
  );
}

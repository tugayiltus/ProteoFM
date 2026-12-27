import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useLocationTree } from '../locations/locations';
import { VendorDialog } from '../vendors/VendorDialog';
import { StaysBehind } from './StaysBehind';
import { useRefreshAssets, type AssetDetails } from './assets';
import { useTransferSteps } from './transfers';

/** Asks for a move to another site. It moves nothing until one person of each site has accepted. */
export function TransferDialog({ asset, onClose }: { asset: AssetDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const { request } = useTransferSteps();
  const { data: tree = [], error } = useLocationTree();
  const form = useForm({
    initial: { toFacilityId: '', reason: '' },
    required: ['toFacilityId', 'reason'],
    submit: async ({ toFacilityId, reason }) => {
      await request({ assetId: asset.id, toFacilityId, reason: reason.trim() });
      onClose();
    },
  });
  const sites = tree.filter(({ id, kind, isActive, isSample }) => kind === 'Facility' && isActive && !isSample && id !== asset.facilityId);
  return (
    <VendorDialog title={t('transfers.ask')} subtitle={asset.name} saveLabel={t('transfers.ask')} form={form} refresh={refresh} onClose={onClose}>
      <Text color="secondary">{t('transfers.askHelp')}</Text>
      <StaysBehind site={tree.find(({ id }) => id === asset.facilityId)?.name ?? ''} />
      <ProblemBanner error={error} />
      <Selector
        {...form.field('toFacilityId')}
        label={t('transfers.newSite')}
        placeholder={t('common.choose')}
        options={sites.map((site) => namedOption(t, site))}
        hasSearch
      />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </VendorDialog>
  );
}

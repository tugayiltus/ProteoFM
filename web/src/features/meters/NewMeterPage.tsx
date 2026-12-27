import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAsset, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { MeterForm } from './MeterForm';
import { meterAddress, METERS_ADDRESS, useRefreshMeters } from './meters';

/** A new meter of one asset. */
export default function NewMeterPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshMeters();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const asset = useAsset(assetId);
  const tree = useLocationTree();
  const error = tree.error ?? asset.error;
  const isReady = tree.data && (!assetId || asset.data);
  return (
    <Page title={t('meters.new')} actions={<Link href={METERS_ADDRESS}>{t('meters.all')}</Link>}>
      <ProblemBanner error={error} />
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && (
        <MeterForm
          key={assetId}
          tree={tree.data}
          asset={asset.data ?? null}
          onSave={async ({ assetId: chosen, unit, kind, terms }) => {
            const body = { assetId: chosen, unit, kind, terms };
            // A second try after a lost answer is only confirmed, without the meter. The list shows it then.
            let next = METERS_ADDRESS;
            await sendOnce(['meter', orgId, body], async (headers) => {
              const { meter } = await unwrap(api.POST('/api/v1/orgs/{orgId}/meters', { params: { path: { orgId } }, headers, body }));
              next = meterAddress(meter.id);
            });
            await refresh();
            await navigate(next, { replace: true });
          }}
        />
      )}
    </Page>
  );
}

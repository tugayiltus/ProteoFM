import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useAsset, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { MeasurementForm } from './MeasurementForm';
import { measurementAddress, MEASUREMENTS_ADDRESS, useRefreshMeasurements } from './measurements';

/** A new measurement of one asset or one location. */
export default function NewMeasurementPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshMeasurements();
  const address = useAddressFilter();
  const assetId = address.id('asset');
  const locationId = address.id('location');
  const asset = useAsset(assetId);
  const tree = useLocationTree();
  const error = tree.error ?? asset.error;
  const isReady = tree.data && (!assetId || asset.data);
  return (
    <Page title={t('measurements.new')} actions={<Link href={MEASUREMENTS_ADDRESS}>{t('measurements.all')}</Link>}>
      <ProblemBanner error={error} />
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && (
        <MeasurementForm
          key={`${assetId} ${locationId}`}
          tree={tree.data}
          asset={asset.data ?? null}
          // A site as a whole cannot be measured.
          location={tree.data.find(({ id, kind }) => id === locationId && kind !== 'Facility') ?? null}
          onSave={async ({ isActive: _isNew, ...body }) => {
            // A second try after a lost answer is only confirmed, without the measurement. The list shows it then.
            let next = MEASUREMENTS_ADDRESS;
            await sendOnce(['measurement', orgId, body], async (headers) => {
              const { measurement } = await unwrap(api.POST('/api/v1/orgs/{orgId}/measurements', { params: { path: { orgId } }, headers, body }));
              next = measurementAddress(measurement.id);
            });
            await refresh();
            await navigate(next, { replace: true });
          }}
        />
      )}
    </Page>
  );
}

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
import { PlanForm } from './PlanForm';
import { planAddress, PLANS_ADDRESS, useRefreshMaintenance } from './maintenance';

/** A new maintenance plan. The address can name the asset that it is about. */
export default function NewPlanPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshMaintenance();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const asset = useAsset(assetId);
  const tree = useLocationTree();
  const error = tree.error ?? asset.error;
  const isReady = tree.data && (!assetId || asset.data);
  return (
    <Page title={t('maintenance.new')} actions={<Link href={PLANS_ADDRESS}>{t('maintenance.all')}</Link>}>
      <ProblemBanner error={error} />
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && (
        <PlanForm
          key={assetId}
          tree={tree.data}
          asset={asset.data ?? null}
          onSave={async (chosen, terms) => {
            const body = { assetId: chosen, terms };
            // A second try after a lost answer is only confirmed, without the plan. The list shows it then.
            let next = PLANS_ADDRESS;
            await sendOnce(['maintenance-plan', orgId, body], async (headers) => {
              const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/maintenance-plans', { params: { path: { orgId } }, headers, body }));
              next = planAddress(id);
            });
            await refresh();
            await navigate(next, { replace: true });
          }}
        />
      )}
    </Page>
  );
}

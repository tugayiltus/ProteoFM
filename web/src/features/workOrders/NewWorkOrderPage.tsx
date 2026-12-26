import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAsset, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { WorkOrderForm } from './WorkOrderForm';
import { useTemplate } from './templates';
import { useRefreshWorkOrders, workOrderAddress, WORK_ORDERS_ADDRESS } from './workOrders';

/** New work without a request. The address can name the asset or the place that it is about, and the template that it starts with. */
export default function NewWorkOrderPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const asset = useAsset(assetId);
  const templateId = address.get('template');
  const template = useTemplate(templateId);
  const placeId = address.get('place');
  const tree = useLocationTree();
  const error = tree.error ?? asset.error ?? template.error;
  const isReady = tree.data && (!assetId || asset.data) && (!templateId || template.data);
  return (
    <Page title={t('workOrders.new')} actions={<Link href={WORK_ORDERS_ADDRESS}>{t('workOrders.all')}</Link>}>
      <ProblemBanner error={error} />
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && (
        <WorkOrderForm
          key={`${assetId} ${placeId} ${templateId}`}
          tree={tree.data}
          asset={asset.data ?? null}
          place={tree.data.find(({ id }) => id === placeId) ?? null}
          template={template.data ?? null}
          onSave={async (body) => {
            const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId } }, body }));
            await refresh();
            await navigate(workOrderAddress(id), { replace: true });
          }}
        />
      )}
    </Page>
  );
}

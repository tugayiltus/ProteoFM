import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useSignedIn } from '../../shell/useSignedIn';
import { useAsset, useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { WorkOrderForm, type WorkOrderFormProps } from './WorkOrderForm';
import { useTemplate } from './templates';
import { useRefreshWorkOrders, workOrderAddress, WORK_ORDERS_ADDRESS } from './workOrders';

/** One open form. It creates one work order, also when its answer is lost and the person tries again. */
function NewWork(start: Omit<WorkOrderFormProps, 'onSave'>) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const { isAlreadySent, create } = useCreateOnce();
  if (isAlreadySent) {
    return <Banner role="status" status="success" container="card" title={t('workOrders.alreadySent')} />;
  }

  return (
    <WorkOrderForm
      {...start}
      onSave={async (body) => {
        const id = await create((headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId } }, headers, body })));
        await refresh();
        if (id) {
          await navigate(workOrderAddress(id), { replace: true });
        }
      }}
    />
  );
}

/** New work without a request. The address can name the asset or the place that it is about, and the template that it starts with. */
export default function NewWorkOrderPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const asset = useAsset(assetId);
  const templateId = address.get('template');
  const template = useTemplate(templateId);
  const tree = useLocationTree();
  const locationId = assetId ? null : address.get('location');
  const place = tree.data?.find(({ id, isActive, facilityId }) => id === locationId && isActive && isAllowedIn(account, 'ManageWorkOrders', facilityId));
  const error = tree.error ?? asset.error ?? template.error;
  const isReady = tree.data && (!assetId || asset.data) && (!templateId || template.data);
  return (
    <Page title={t('workOrders.new')} actions={<Link href={WORK_ORDERS_ADDRESS}>{t('workOrders.all')}</Link>}>
      <ProblemBanner error={error} />
      {tree.data && locationId && !place && <Banner status="warning" container="card" title={t('locations.notHere')} />}
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && (
        <NewWork
          key={`${assetId} ${locationId} ${templateId}`}
          tree={tree.data}
          asset={asset.data ?? null}
          place={place ?? null}
          template={template.data ?? null}
        />
      )}
    </Page>
  );
}

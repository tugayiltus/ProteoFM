import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { WorkOrderForm } from '../workOrders/WorkOrderForm';
import { useRefreshWorkOrders } from '../workOrders/workOrders';
import { CallFields } from './CallFields';
import { callAddress, FIELD_SERVICE_ADDRESS } from './fieldService';
import { useCallFields } from './useCallFields';

/** One open form. It takes one call, also when its answer is lost and the person tries again. */
function NewCall({ tree, place }: { tree: LocationItem[]; place: LocationItem | null }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const call = useCallFields();
  const { isAlreadySent, create } = useCreateOnce();
  if (isAlreadySent) {
    return <Banner role="status" status="success" container="card" title={t('workOrders.alreadySent')} />;
  }

  return (
    <WorkOrderForm
      tree={tree}
      place={place}
      extra={<CallFields call={call} />}
      isExtraUnsaved={call.isUnsaved}
      saveLabel={t('fieldService.takeCall')}
      onSave={(work) => call.send(async (fields) => {
        const id = await create(async (headers) => (
          (await unwrap(api.POST('/api/v1/orgs/{orgId}/service-calls', { params: { path: { orgId } }, headers, body: { ...fields, work } }))).work
        ));
        await refresh();
        if (id) {
          await navigate(address.carryTo(callAddress(id), {}), { replace: true });
        }
      })}
    />
  );
}

/** A call that somebody takes. The site that the list was about is chosen already. */
export default function NewCallPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data: tree, error } = useLocationTree();
  const site = address.id('site');
  const place = tree?.find(({ id, kind, isActive }) => id === site && kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  return (
    <Page title={t('fieldService.takeCall')} actions={<Link href={address.carryTo(FIELD_SERVICE_ADDRESS, {})}>{t('fieldService.back')}</Link>}>
      <ProblemBanner error={error} />
      {!tree && !error && <Spinner label={t('common.loading')} />}
      {tree && <NewCall tree={tree} place={place ?? null} />}
    </Page>
  );
}

import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { WorkOrderForm } from './WorkOrderForm';
import { useRefreshWorkOrders, useWorkOrder, workOrderAddress, type WorkOrderDetails } from './workOrders';

function EditWorkOrder({ workOrder, tree, isLocked, onReload }: {
  workOrder: WorkOrderDetails;
  tree: LocationItem[];
  isLocked: boolean;
  onReload: () => Promise<unknown>;
}) {
  const navigate = useNavigate();
  const refresh = useRefreshWorkOrders();
  // What the person saw stays the base, also when the work order is read again behind the form.
  const [start] = useState(workOrder);
  const path = { orgId: useOrgId(), id: start.id };
  return (
    <WorkOrderForm
      tree={tree}
      edited={start}
      isLocked={isLocked}
      onReload={onReload}
      onSave={async ({ facilityId: _site, assignment: _target, ...change }) => {
        const body = { ...change, version: start.version };
        await unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}', { params: { path }, body }));
        await refresh();
        await navigate(workOrderAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes what the work is. Who does it is decided elsewhere. */
export default function EditWorkOrderPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  // An open form stays when the work ends meanwhile, so that nobody loses what they typed.
  const [openId, setOpenId] = useState<string | null>(null);
  const { data, error, refetch } = useWorkOrder(id);
  const tree = useLocationTree();
  const problem = error ?? tree.error;
  const reload = async () => {
    await refetch({ throwOnError: true });
    setOpenId(null);
    setRound((count) => count + 1);
  };
  if (data?.canEdit && openId !== id) {
    setOpenId(id);
  }

  return (
    <Page
      title={data ? t('departments.editTitle', { name: data.title }) : t('workOrders.title')}
      actions={<Link href={workOrderAddress(id)}>{t('workOrders.back')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && !data.canEdit && <Text>{t('workOrders.fixed')}</Text>}
      {data && openId === id && tree.data && (
        <EditWorkOrder key={`${id}/${round}`} workOrder={data} tree={tree.data} isLocked={!data.canEdit} onReload={reload} />
      )}
    </Page>
  );
}

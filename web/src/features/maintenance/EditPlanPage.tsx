import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { PlanForm } from './PlanForm';
import { newestRevision, planAddress, usePlan, type PlanDetails } from './maintenance';
import { usePlanChanges } from './usePlanChanges';

function EditPlan({ plan, tree, onReload }: { plan: PlanDetails; tree: LocationItem[]; onReload: () => Promise<unknown> }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the plan is read again behind the form.
  const [start] = useState(plan);
  const { change } = usePlanChanges(start.id);
  return (
    <PlanForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async (_asset, terms, reason) => {
        await change({ version: start.version, reason, terms });
        await navigate(planAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes the conditions of a plan. They wait as a draft until somebody publishes them. */
export default function EditPlanPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  const { data, error, refetch } = usePlan(id);
  const tree = useLocationTree();
  const problem = error ?? tree.error;
  const reload = async () => {
    // When the reading fails, the entries stay, and the page says why.
    if ((await refetch()).isSuccess) {
      setRound((count) => count + 1);
    }
  };
  return (
    <Page
      title={data ? t('departments.editTitle', { name: newestRevision(data)?.terms.title ?? data.asset.name }) : t('maintenance.plans')}
      actions={<Link href={planAddress(id)}>{t('maintenance.back')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditPlan key={`${id}/${round}`} plan={data} tree={tree.data} onReload={reload} />}
    </Page>
  );
}

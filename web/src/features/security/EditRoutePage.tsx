import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { RouteForm } from './RouteForm';
import { patrolRouteAddress, usePatrolRoute, usePatrolRouteSteps, type RouteDetails } from './patrolRoutes';

function EditRoute({ route, tree, onReload }: { route: RouteDetails; tree: LocationItem[]; onReload: () => void }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the route is read again behind the form.
  const [start] = useState(route);
  const { change } = usePatrolRouteSteps();
  return (
    <RouteForm
      tree={tree}
      edited={start}
      onReload={onReload}
      onSave={async (_site, terms, patrol) => {
        await change(start.id, { version: start.program.version, terms, patrol });
        await navigate(patrolRouteAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes a patrol route. A patrol that already exists keeps what it was made with. */
export default function EditRoutePage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  const { data, error, refetch } = usePatrolRoute(id);
  const tree = useLocationTree();
  const problem = error ?? tree.error;
  const reload = async () => {
    await refetch();
    setRound((count) => count + 1);
  };
  return (
    <Page
      title={data ? t('departments.editTitle', { name: data.program.item.name }) : t('patrolRoutes.one')}
      actions={<Link href={patrolRouteAddress(id)}>{t('patrolRoutes.back')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && tree.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && tree.data && <EditRoute key={`${id}/${round}`} route={data} tree={tree.data} onReload={() => void reload()} />}
    </Page>
  );
}

import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useLocationTree } from '../locations/locations';
import { RouteForm } from './RouteForm';
import { patrolRouteAddress, PATROL_ROUTES_ADDRESS, usePatrolRouteSteps } from './patrolRoutes';

/** A new patrol route. The address can name the site that it is about. */
export default function NewRoutePage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { id: idOf } = useAddressFilter();
  const { create } = usePatrolRouteSteps();
  const { data: tree, error } = useLocationTree();
  return (
    <Page title={t('patrolRoutes.new')} actions={<Link href={PATROL_ROUTES_ADDRESS}>{t('patrolRoutes.all')}</Link>}>
      <ProblemBanner error={error} />
      {!tree && !error && <Spinner label={t('common.loading')} />}
      {tree && (
        <RouteForm
          tree={tree}
          site={idOf('site')}
          onSave={async (facilityId, terms, patrol) => {
            const route = await create({ facilityId, terms, patrol });
            await navigate(route ? patrolRouteAddress(route.id) : PATROL_ROUTES_ADDRESS, { replace: true });
          }}
        />
      )}
    </Page>
  );
}

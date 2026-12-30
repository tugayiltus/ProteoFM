import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useOrgId } from '../assets/assets';
import { useCatalogue } from '../reportCatalogue/catalogue';
import { DashboardEditor } from './DashboardEditor';
import { dashboardAddress, DASHBOARDS_ADDRESS, useRefreshDashboards } from './dashboards';
import { EMPTY_DASHBOARD } from './draft';

/** A new dashboard. It belongs to the person who makes it. */
export default function NewDashboardPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshDashboards();
  const { data: reports, error } = useCatalogue();
  const { isAlreadySent, create } = useCreateOnce();
  return (
    <Page title={t('dashboards.new')} actions={<Button label={t('dashboards.all')} href={DASHBOARDS_ADDRESS} />}>
      <ProblemBanner error={error} />
      {!reports && !error && <Spinner label={t('common.loading')} />}
      {isAlreadySent && <Banner role="status" status="success" container="card" title={t('dashboards.alreadySent')} />}
      {reports && !isAlreadySent && (
        <DashboardEditor
          initial={EMPTY_DASHBOARD}
          reports={reports}
          onSave={async (body) => {
            const id = await create((headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/dashboards', { params: { path: { orgId } }, headers, body })));
            await refresh();
            if (id) {
              await navigate(dashboardAddress(id), { replace: true });
            }
          }}
        />
      )}
    </Page>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { useCatalogue, type ReportItem } from '../reportCatalogue/catalogue';
import { DashboardEditor } from './DashboardEditor';
import { dashboardAddress, useDashboard, useRefreshDashboards, type DashboardItem } from './dashboards';

function Editor({ dashboard, reports, readAgain }: {
  dashboard: DashboardItem; reports: readonly ReportItem[]; readAgain: () => Promise<DashboardItem | undefined>;
}) {
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshDashboards();
  // The page reads the dashboard again by itself. The version is the one that the entries were made for until the person decides otherwise.
  const [{ id, version, name, sharedWith, cards }, setKnown] = useState(dashboard);
  return (
    <DashboardEditor
      initial={{ name, sharedWith, cards: cards.map(({ card }) => card) }}
      reports={reports}
      onSave={async (content) => {
        const body = { ...content, version };
        await sendOnce(['dashboard', orgId, id, body], (headers) => (
          unwrap(api.PUT('/api/v1/orgs/{orgId}/dashboards/{id}', { params: { path: { orgId, id } }, headers, body }))
        ));
        await refresh();
        await navigate(dashboardAddress(id), { replace: true });
      }}
      onCatchUp={async () => {
        const newest = await readAgain();
        if (newest) {
          setKnown(newest);
        }

        return newest !== undefined;
      }}
    />
  );
}

/** Changes one of the own dashboards. */
export default function EditDashboardPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useDashboard(id);
  const { data: reports, error: reportsError } = useCatalogue();
  const problem = error ?? reportsError;
  return (
    <Page title={t('dashboards.edit')} actions={<Button label={data?.name ?? t('dashboards.one')} href={dashboardAddress(id)} />}>
      <ProblemBanner error={problem} />
      {!(data && reports) && !problem && <Spinner label={t('common.loading')} />}
      {data && !data.isOwn && <EmptyState title={t('dashboards.onlyOwner')} headingLevel={2} />}
      {data?.isOwn && reports && (
        <Editor
          key={id}
          dashboard={data}
          reports={reports}
          readAgain={async () => {
            const answer = await refetch();
            return answer.isSuccess ? answer.data : undefined;
          }}
        />
      )}
    </Page>
  );
}

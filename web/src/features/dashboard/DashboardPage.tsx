import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { ViewLinks } from '../operationViews/ViewLinks';
import { PeriodFilter } from '../reports/PeriodFilter';
import { SiteFilter } from '../reports/SiteFilter';
import { isEmpty, periodOf } from '../reports/period';
import { useDashboard, useWorkOverview } from '../reports/reports';
import { countedWorkAddress, newWorkOrderAddress, WORK_ORDERS_ADDRESS } from '../workOrders/workOrders';
import { DailySections, WarningSection } from './DailySections';
import { DepartmentSection } from './DepartmentSection';
import { AssetSection, ActivitySection } from './OtherSections';
import { WorkSections } from './WorkSections';

const TODAY = { today: true, from: null, to: null };
/** The short cuts keep the chosen site where the page knows a filter for it. */
const shortcutsIn = (site: string | null) => ({
  TodaysWork: countedWorkAddress({ period: TODAY, site, measure: 'DueToday' }),
  AllWork: inSite(WORK_ORDERS_ADDRESS, site),
  NewWorkOrder: newWorkOrderAddress(),
  Approvals: inSite('/operations/approvals', site),
  NewRequest: '/portal/requests/new',
  InviteMember: '/admin/invitations',
  Reports: inSite('/reports/work-orders', site),
  Activity: inSite('/activity', site),
  ScanLabel: '/scan',
} as const satisfies Record<components['schemas']['DashboardShortcut'], string>);
const FIGURE_RIGHTS = ['ViewWorkOrders', 'ViewAssets'] as const;

/** What needs attention now, and the way to it. The server decides what this person gets. */
export default function DashboardPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const site = address.id('site');
  const chosen = periodOf(address.text);
  const period = isEmpty(chosen) ? TODAY : chosen;
  const { data, error } = useDashboard({ site, period });
  const canSeeWork = isAllowedSomewhere(account, 'ViewWorkOrders');
  const { data: overview, error: overviewError } = useWorkOverview({ site, period }, canSeeWork);
  const shortcuts = shortcutsIn(site);
  const hasFigures = FIGURE_RIGHTS.some((right) => isAllowedSomewhere(account, right));
  return (
    <Page title={t('dashboard.title')}>
      {hasFigures && (
        <HStack gap={3} wrap="wrap" vAlign="end">
          <SiteFilter address={address} rights={FIGURE_RIGHTS} />
          <PeriodFilter address={address} period={chosen} isTodayDefault />
        </HStack>
      )}
      <ProblemBanner error={error} />
      <ProblemBanner error={overviewError} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.summary && <WorkSections dashboard={data} summary={data.summary} site={site} period={period} />}
      {data && canSeeWork && !overview && !overviewError && <Spinner label={t('common.loading')} />}
      {data && overview && <DailySections overview={overview} site={site} period={period} />}
      {data && canSeeWork && <DepartmentSection address={address} site={site} period={period} />}
      {data?.criticalAssets && <AssetSection critical={data.criticalAssets} site={site} />}
      {data && overview && <WarningSection assets={overview.criticalAssets} />}
      {data && hasFigures && <ActivitySection items={data.activities} site={site} />}
      {data && !data.summary && !data.criticalAssets && <EmptyState title={t('dashboard.nothing')} headingLevel={2} />}
      {data && <ViewLinks address={address} />}
      {data && data.shortcuts.length > 0 && (
        <VStack gap={2}>
          <Heading level={3} accessibilityLevel={2}>{t('dashboard.shortcuts')}</Heading>
          <HStack gap={2} wrap="wrap">
            {data.shortcuts.map((name) => <Button key={name} label={t(`dashboard.${name}`)} href={shortcuts[name]} />)}
          </HStack>
        </VStack>
      )}
    </Page>
  );
}

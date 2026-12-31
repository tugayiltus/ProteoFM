import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedSomewhere, type Account, type Permission } from '../../api/session';
import { useOrgId } from '../assets/assets';

export type ReportItem = components['schemas']['ReportItem'];
export type ReportGroup = components['schemas']['ReportGroup'];

export const CATALOGUE_ADDRESS = '/reports';
export const reportAddress = (id: string) => `/reports/${id}`;

/** In the order of the page. */
export const REPORT_GROUPS = ['Operations', 'Maintenance', 'Inspection', 'MaterialAndCost'] as const satisfies readonly ReportGroup[];

/** Everything that is read about reports, dashboards and their results. A lost right takes the results away again. */
export const catalogueRoot = (orgId: string) => ['orgs', orgId, 'report-catalogue'] as const;

/** Every report that there is, with its name in the language of the person. */
export function useCatalogue() {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return useQuery({
    queryKey: [...catalogueRoot(orgId), 'list', i18n.language],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/report-catalogue', { params: { path: { orgId } }, signal })),
  });
}

/** The reports with a page of their own. They ask further questions, so the catalogue leads to them too. */
const OWN_PAGES = [
  { href: '/reports/operations', text: 'operations', title: 'operationViews.title', needs: [] },
  { href: '/reports/work-orders', text: 'workOrders', title: 'reports.title', needs: [] },
  { href: '/reports/critical-assets', text: 'criticalAssets', title: 'reliability.criticalTitle', needs: ['ViewAssets'] },
  { href: '/reports/cleaning', text: 'cleaning', title: 'nav.cleaningReport', needs: [] },
  { href: '/reports/inspections', text: 'inspections', title: 'nav.inspectionHistory', needs: [] },
  { href: '/reports/patrols', text: 'patrols', title: 'nav.patrolReport', needs: [] },
  { href: '/reports/incidents', text: 'incidents', title: 'nav.incidentReport', needs: ['HandleIncidents'] },
] as const satisfies readonly { href: string; text: string; title: string; needs: readonly Permission[] }[];

export const ownPagesFor = (account: Account) => OWN_PAGES.filter(({ needs }) => needs.every((right) => isAllowedSomewhere(account, right)));

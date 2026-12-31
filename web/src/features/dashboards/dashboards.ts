import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { filterQuery, type ReportFilter } from '../reportCatalogue/result';

type Schemas = components['schemas'];
export type DashboardCard = Schemas['DashboardCard'];
export type DashboardCardItem = Schemas['DashboardCardItem'];
export type DashboardAnswer = Pick<Schemas['DashboardCardResult'], 'result' | 'before'>;
export type DashboardItem = Schemas['DashboardItem'];
export type DashboardSummary = Schemas['DashboardSummary'];

export const DASHBOARDS_ADDRESS = '/dashboards';
export const NEW_DASHBOARD_ADDRESS = `${DASHBOARDS_ADDRESS}/new`;
export const dashboardAddress = (id: string) => `${DASHBOARDS_ADDRESS}/${id}`;
export const editDashboardAddress = (id: string) => `${dashboardAddress(id)}/edit`;

/** Only the first records of a card are shown. Its link leads to all of them. */
export const CARD_ROWS = 5;
const MINUTE_MS = 60_000;
const CLOSED: readonly number[] = [403, 404];

/** The person may not read it, or not any more. The server does not say which, so that nobody learns what there is. */
export const isClosed = (error: unknown) => error instanceof ApiError && CLOSED.includes(error.status);

export const dashboardRoot = (orgId: string) => ['orgs', orgId, 'dashboards'] as const;
const cardsKey = (orgId: string, id: string) => [...dashboardRoot(orgId), 'cards', id] as const;

export function useRefreshDashboards() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: dashboardRoot(orgId) });
}

export function useDashboards(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...dashboardRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/dashboards', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useDashboard(id: string) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return useQuery({
    queryKey: [...dashboardRoot(orgId), 'dashboard', id, i18n.language],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/dashboards/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Takes every figure of a dashboard out of the memory of the browser. */
export function useForgetCards(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.removeQueries({ queryKey: cardsKey(orgId, id) });
}

/**
 * The figures of one card, or null when the person may not see them any more. The null takes the place of the figures that were there,
 * so neither the page nor the memory of the browser keeps them. A page that nobody looks at asks for nothing.
 */
export function useCard(dashboardId: string, { id, refreshMinutes }: DashboardCard, asked: ReportFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const client = useQueryClient();
  const card = [...cardsKey(orgId, dashboardId), id];
  const question = filterQuery(asked);
  return useQuery({
    queryKey: [...card, i18n.language, question],
    queryFn: async ({ signal }) => {
      try {
        return await unwrap(api.GET('/api/v1/orgs/{orgId}/dashboards/{id}/cards/{cardId}', {
          params: { path: { orgId, id: dashboardId, cardId: id }, query: { ...question, page: 1, pageSize: CARD_ROWS } }, signal,
        }));
      } catch (error) {
        if (!isClosed(error)) {
          throw error;
        }

        client.removeQueries({ queryKey: card, type: 'inactive' });
        return null;
      }
    },
    refetchInterval: ({ state }) => (refreshMinutes && state.data !== null ? refreshMinutes * MINUTE_MS : false),
    refetchIntervalInBackground: false,
  });
}

export function useRemoveDashboard({ id, version }: Pick<DashboardItem, 'id' | 'version'>) {
  const orgId = useOrgId();
  return useMutation({
    mutationFn: () => unwrap(api.DELETE('/api/v1/orgs/{orgId}/dashboards/{id}', { params: { path: { orgId, id }, query: { version } } })),
  });
}

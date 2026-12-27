import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';

type Schemas = components['schemas'];

export type ObligationItem = Schemas['EnvironmentObligationItem'];
export type ObligationDetails = Schemas['EnvironmentObligationDetails'];
export type ThresholdItem = Schemas['EnvironmentThresholdItem'];
export type DocumentItem = Schemas['EnvironmentDocumentItem'];
export type BreachItem = Schemas['EnvironmentBreachItem'];
export type PeriodItem = Schemas['EnvironmentPeriodItem'];
export type Medium = Schemas['EnvironmentMedium'];
export type PeriodState = Schemas['EnvironmentPeriodState'];

export const MEDIA = ['Waste', 'Water', 'Air', 'Noise'] as const satisfies readonly Medium[];
export const PERIOD_STATES = ['Waiting', 'Missing', 'Within', 'Outside', 'Unjudged'] as const satisfies readonly PeriodState[];
export const PERIOD_COLORS = {
  Waiting: 'info', Missing: 'error', Within: 'success', Outside: 'error', Unjudged: 'warning',
} as const satisfies Record<PeriodState, string>;
export const THRESHOLD_COLORS = {
  Draft: 'warning', Approved: 'neutral', Refused: 'neutral',
} as const satisfies Record<ThresholdItem['state'], string>;

export const OBLIGATIONS_ADDRESS = '/environment/obligations';
export const obligationAddress = (id: string) => `${OBLIGATIONS_ADDRESS}/${id}`;

const environmentRoot = (orgId: string) => ['orgs', orgId, 'environment'] as const;

interface Filter { medium: Medium | null; site: string | null; hasMissing: boolean; page: number }

export function useObligations({ medium, site, hasMissing, page }: Filter) {
  const orgId = useOrgId();
  const query = { ...(medium && { medium }), ...(site && { facilityId: site }), ...(hasMissing && { hasMissing }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...environmentRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/environment-obligations', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useObligation(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...environmentRoot(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/environment-obligations/{id}', { params: { path: { orgId, id } }, signal })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.documents.map(({ file }) => file?.scanState ?? null)),
  });
}

/** The periods of one obligation, the latest first. */
export function usePeriods(id: string, state: PeriodState | null, page: number) {
  const orgId = useOrgId();
  const query = { ...(state && { state }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...environmentRoot(orgId), 'one', id, 'periods', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/environment-obligations/{id}/periods', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** Reads every obligation again. */
export function useRefreshObligations() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: environmentRoot(orgId) });
}

/** Writes a measured value or a limit with its unit, as the language of the page does. */
export function useAmount() {
  const { i18n } = useTranslation();
  const number = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 20 });
  return (value: number, unit: string) => `${number.format(value)} ${unit}`;
}

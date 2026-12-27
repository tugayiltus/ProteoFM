import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { fileBody, pauseWhileChecked } from '../files/files';
import { refused, type useWrongEntries } from '../maintenance/schedule';

type Schemas = components['schemas'];

export type ObligationItem = Schemas['EnvironmentObligationItem'];
export type ObligationDetails = Schemas['EnvironmentObligationDetails'];
export type ThresholdItem = Schemas['EnvironmentThresholdItem'];
export type DocumentItem = Schemas['EnvironmentDocumentItem'];
export type BreachItem = Schemas['EnvironmentBreachItem'];
export type PeriodItem = Schemas['EnvironmentPeriodItem'];
export type NewObligation = Schemas['NewEnvironmentObligation'];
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

/** Refuses to save while a field shows a text that it cannot read. The form would send the value before it. */
export function refuseWrong(wrong: ReturnType<typeof useWrongEntries>) {
  const names = wrong.names();
  if (names.length > 0) {
    throw refused(Object.fromEntries(names.map((name) => [name, ['invalid']])));
  }
}

/** Sends a change that counts once, and reads the obligations again. */
function useSendObligation() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: environmentRoot(orgId) });
  const send = async <T>(content: readonly unknown[], post: (headers: Record<string, string>) => Promise<T>): Promise<T | null> => {
    let answer: T | null = null;
    await sendOnce([orgId, 'environment', ...content], async (headers) => {
      answer = await post(headers);
    });
    await refresh();
    return answer;
  };
  return { orgId, send, refresh };
}

export function useCreateObligation() {
  const { orgId, send } = useSendObligation();
  return (body: NewObligation) => send(['create', body], (headers) => (
    unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations', { params: { path: { orgId } }, headers, body }))
  ));
}

/** Every change of one obligation. */
export function useObligationSteps(id: string) {
  const { orgId, send, refresh } = useSendObligation();
  const path = { orgId, id };
  return {
    refresh,
    change: (body: Schemas['EnvironmentObligationChange']) => send(['change', id, body], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/environment-obligations/{id}', { params: { path }, headers, body }))
    )),
    addThreshold: (body: Schemas['NewEnvironmentThreshold']) => send(['limit', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/thresholds', { params: { path }, headers, body }))
    )),
    approveThreshold: (thresholdId: string) => send(['approve', id, thresholdId], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/thresholds/{thresholdId}/approve', {
        params: { path: { ...path, thresholdId } }, headers,
      }))
    )),
    refuseThreshold: (thresholdId: string, body: Schemas['EnvironmentThresholdRefusal']) => send(['refuse', id, thresholdId, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/thresholds/{thresholdId}/refuse', {
        params: { path: { ...path, thresholdId } }, headers, body,
      }))
    )),
    addDocument: (body: Schemas['NewEnvironmentDocument']) => send(['document', id, body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/documents', { params: { path }, headers, body }))
    )),
    addFile: async (documentId: string, file: File) => {
      try {
        await unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/documents/{documentId}/files', {
          params: { path: { ...path, documentId }, query: { name: file.name } }, ...fileBody(file),
        }));
      } finally {
        // After a lost answer the file can have arrived. A document takes only one, so the page has to know.
        await refresh();
      }
    },
    /** Opens the form of a period. It is filled in and handed in on the page of the inspection. */
    record: (firstDay: string) => send(['record', id, firstDay], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/environment-obligations/{id}/periods/{firstDay}/record', { params: { path: { ...path, firstDay } }, headers }))
    )),
  };
}

/** Writes a measured value or a limit with its unit, as the language of the page does. */
export function useAmount() {
  const { i18n } = useTranslation();
  const number = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 20 });
  return (value: number, unit: string) => `${number.format(value)} ${unit}`;
}

/** Gets the evidence of a site as a file in the language of the interface and hands it to the browser. */
export function useEvidence() {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return async ({ facilityId, from, to }: { facilityId: string; from: string; to: string }) => {
    const query = { facilityId, from, to, language: i18n.language };
    const call = api.GET('/api/v1/orgs/{orgId}/environment-evidence', { params: { path: { orgId }, query }, parseAs: 'blob' });
    const file = await unwrap<Blob>(call);
    const name = fileNameOf((await call).response, `environment-${from}-${to}.xlsx`);
    saveFile(file, name);
    return name;
  };
}

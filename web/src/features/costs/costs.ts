import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import type { ExportFormat } from '../parts/parts';

type Schemas = components['schemas'];
export type CostItem = Schemas['CostItem'];
export type CostKind = Schemas['CostKind'];
export type CostTotal = Schemas['CostTotal'];

export const COST_KINDS = ['Labour', 'Part', 'OutsideService', 'Other'] as const satisfies readonly CostKind[];
/** Labour comes from the recorded time and parts from the stock. Only the rest is entered by a person. */
export const ENTERED_KINDS = ['OutsideService', 'Other'] as const satisfies readonly CostKind[];

export const COSTS_ADDRESS = '/costs';

/** Which lines are shown and added up. Everything is optional. */
export interface CostFilter {
  facilityId?: string | null; assetId?: string | null; workOrderId?: string | null; departmentId?: string | null;
  kind?: CostKind | null; currency?: string | null; from?: string | null; to?: string | null;
}

/** Leaves out what nobody has chosen. */
export const given = <T extends object>(filter: T) => (
  Object.fromEntries(Object.entries(filter).filter(([, value]) => value !== null)) as { [K in keyof T]?: NonNullable<T[K]> }
);

const RATE_UNITS = 10_000;
/** So many units of a rate for so many minutes are one hundredth of the currency. */
const UNITS_OF_CENT = 60 * RATE_UNITS / 100;
const CENTS = 100;

/** The time at the price of one hour, rounded like on the server. Whole units, because 0.1 has no exact number. */
export const priceOfHours = (minutes: number, hourlyRate: number) => (
  Math.floor((Math.round(hourlyRate * RATE_UNITS) * minutes + UNITS_OF_CENT / 2) / UNITS_OF_CENT) / CENTS
);

export const costsRoot = (orgId: string) => ['orgs', orgId, 'costs'] as const;

/** Whether a person entered this line and nobody has taken it back yet. The server has the last word. */
export const isReversible = ({ kind, reversesId, isReversed }: CostItem) => (
  ENTERED_KINDS.some((entered) => entered === kind) && reversesId === null && !isReversed
);

export function useRefreshCosts() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: costsRoot(orgId) });
}

export function useCosts(filter: CostFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/costs', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** The sums that the server has counted over every page. */
export function useCostSummary(filter: CostFilter) {
  const orgId = useOrgId();
  const query = given(filter);
  return useQuery({
    queryKey: [...costsRoot(orgId), 'summary', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/costs/summary', { params: { path: { orgId }, query }, signal })),
  });
}

/** The server writes the file without a filter by currency. Gets every line of the rest as a file in the language of the interface and hands it to the browser. */
export function useCostExport(filter: CostFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return useMutation({
    mutationFn: async (format: ExportFormat) => {
      const query = { ...given({ ...filter, currency: null }), format, language: i18n.language };
      const call = api.GET('/api/v1/orgs/{orgId}/costs/export', { params: { path: { orgId }, query }, parseAs: 'blob' });
      const file = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `costs.${format.toLowerCase()}`);
      saveFile(file, name);
      return name;
    },
  });
}

/** Sends one change. It counts once, also when it is sent again after a lost connection. */
export function useSendCost() {
  const orgId = useOrgId();
  const refresh = useRefreshCosts();
  return async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    try {
      await sendOnce(['costs', orgId, what, body], request);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
}

/** The changes of the lines of cost. */
export function useCostChanges() {
  const orgId = useOrgId();
  const send = useSendCost();
  const path = { orgId };
  return {
    add: (body: Schemas['NewCost']) => send('add', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/costs', { params: { path }, headers, body }))
    )),
    reverse: (id: string, body: Schemas['CostReversal']) => send(`reverse ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/costs/{id}/reverse', { params: { path: { ...path, id } }, headers, body }))
    )),
  };
}

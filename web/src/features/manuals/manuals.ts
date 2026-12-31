import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendForAnswer } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';
import { useRefreshProcedures } from '../procedures/procedures';

type Schemas = components['schemas'];

export type ManualItem = Schemas['ManualItem'];

export const MANUALS_ADDRESS = '/manuals';
export const manualAddress = (id: string) => `/manuals/${id}`;

/** Editions of one manual have the same title, so the edition stands behind it. */
export const manualLabel = ({ title, edition }: Pick<ManualItem, 'title' | 'edition'>) => `${title} (${edition})`;

export type ManualState = 'inForce' | 'ending' | 'upcoming' | 'ended' | 'replaced' | 'withdrawn';

/** What holds for an edition today. A replaced one can stay in force until the day on which the next one starts. */
export function stateOfManual({ withdrawnAt, replacedById, isInForce, startsOn }: ManualItem, today: string): ManualState {
  if (withdrawnAt !== null) {
    return 'withdrawn';
  }

  if (replacedById !== null) {
    return isInForce ? 'ending' : 'replaced';
  }

  if (isInForce) {
    return 'inForce';
  }

  return startsOn > today ? 'upcoming' : 'ended';
}

export const manualsRoot = (orgId: string) => ['orgs', orgId, 'manuals'] as const;

const checkedAgain = (manuals: readonly ManualItem[] | undefined) => pauseWhileChecked(manuals?.map(({ file }) => file?.scanState ?? null));

export function useManuals({ search = '', isInForce = null, seriesId, page }: {
  search?: string; isInForce?: boolean | null; seriesId?: string; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(search && { search }), ...(isInForce !== null && { isInForce }), ...(seriesId && { seriesId }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...manualsRoot(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/manuals', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
    refetchInterval: ({ state }) => checkedAgain(state.data?.items),
  });
}

export function useManual(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...manualsRoot(orgId), 'one', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/manuals/{id}', { params: { path: { orgId, id } } })),
    refetchInterval: ({ state }) => checkedAgain(state.data && [state.data]),
  });
}

/** The procedures with steps from a manual. Only for people who write procedures. */
export function useManualProcedures(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...manualsRoot(orgId), 'procedures', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/manuals/{id}/procedures', { params: { path: { orgId, id } } })),
  });
}

/** Reads the manuals again and the procedures with them: the end of a manual opens a review of its steps. */
export function useRefreshManuals() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refreshProcedures = useRefreshProcedures();
  return async () => {
    await Promise.all([client.invalidateQueries({ queryKey: manualsRoot(orgId) }), refreshProcedures()]);
  };
}

/** Sends a change once and reads the lists again. After a failure too, because the change can have arrived. */
export function useSendManual() {
  const refresh = useRefreshManuals();
  return async <T>(content: readonly unknown[], request: (headers: Record<string, string>) => Promise<T>): Promise<T | null> => {
    try {
      return await sendForAnswer(content, request);
    } finally {
      // The button waits for the new list. Otherwise it could leave the page after the focus was looked after.
      await refresh();
    }
  };
}

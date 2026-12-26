import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { roundRoot } from './rounds';

type Schemas = components['schemas'];

export type ProgramItem = Schemas['InspectionProgramItem'];
export type ProgramDetails = Schemas['InspectionProgramDetails'];
export type ProgramTerms = Schemas['InspectionProgramTerms'];

export const PROGRAMS_ADDRESS = '/inspection-programs';
export const NEW_PROGRAM_ADDRESS = '/inspection-programs/new';
export const programAddress = (id: string) => `/inspection-programs/${id}`;
export const editProgramAddress = (id: string) => `/inspection-programs/${id}/edit`;

const root = (orgId: string) => ['inspection-programs', orgId] as const;

export function usePrograms({ site, page }: { site: string | null; page: number }) {
  const orgId = useOrgId();
  const query = { ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-programs', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useProgram(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspection-programs/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Changes of programs. Each one counts once, also when it is sent again after a lost connection. */
export function useProgramChanges() {
  const orgId = useOrgId();
  const client = useQueryClient();
  /** A change of a program can end a period, so the rounds are read again too. */
  const refresh = () => Promise.all([root(orgId), roundRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
  /** Without an id the first try had arrived, and the list shows what it made. */
  const create = async (content: readonly unknown[], post: (headers: Record<string, string>) => Promise<{ id: string }>) => {
    let id: string | null = null;
    await sendOnce([orgId, ...content], async (headers) => {
      ({ id } = await post(headers));
    });
    await refresh();
    return id;
  };
  return {
    create: (body: Schemas['NewInspectionProgram']): Promise<string | null> => create(['new program', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/inspection-programs', { params: { path: { orgId } }, headers, body }))
    )),
    change: async (id: string, body: Schemas['InspectionProgramChange']) => {
      await sendOnce([orgId, 'program', id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/inspection-programs/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
      await refresh();
    },
    startRound: (id: string): Promise<string | null> => create(['new round', id], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/inspection-programs/{id}/rounds', { params: { path: { orgId, id } }, headers }))
    )),
  };
}

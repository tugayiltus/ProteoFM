import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowed, isAllowedSomewhere, type Account } from '../../api/session';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId, type Entry } from '../assets/assets';

type Schemas = components['schemas'];

export type ProcedureItem = Schemas['ProcedureItem'];
export type ProcedureDraft = Schemas['ProcedureDraft'];
export type PublishedProcedureItem = Schemas['PublishedProcedureItem'];
export type BusinessSector = Schemas['BusinessSector'];

export const PROCEDURES_ADDRESS = '/procedures';
export const FORMS_ADDRESS = '/forms';
export const procedureAddress = (id: string) => `/procedures/${id}`;
export const editProcedureAddress = (id: string) => `/procedures/${id}/edit`;
/** The phone preview of the draft, or of a published version. */
export const previewAddress = (id: string, number?: number) => `/procedures/${id}/preview${number === undefined ? '' : `?version=${number}`}`;

export const SECTORS = [
  'Offices', 'Healthcare', 'Education', 'Hospitality', 'Retail', 'Industry', 'Housing', 'PublicSector', 'Other',
] as const satisfies readonly BusinessSector[];

export const PROCEDURE_STATES = ['Draft', 'Published', 'Archived'] as const;
export type ProcedureState = (typeof PROCEDURE_STATES)[number];

export const stateOf = ({ isActive, publishedNumber }: Pick<ProcedureItem, 'isActive' | 'publishedNumber'>): ProcedureState => {
  if (!isActive) {
    return 'Archived';
  }

  return publishedNumber === null ? 'Draft' : 'Published';
};

const STATE_QUERIES: Record<ProcedureState, { active: boolean; published?: boolean }> = {
  Draft: { active: true, published: false },
  Published: { active: true, published: true },
  Archived: { active: false },
};

/** Whether the person may write procedures. The right counts only for the whole organization, as on the server. */
export const canWriteProcedures = (account: Account) => isAllowed(account, 'ManageCategories');

/** Whether the person may read procedures. Without the right to write, the server shows only what is published. */
export const canReadProcedures = (account: Account) => canWriteProcedures(account) || isAllowedSomewhere(account, 'ManageWorkOrders');

export interface ProcedureFilter {
  search: string;
  state: ProcedureState | null;
  sector: BusinessSector | null;
  subSector: string;
  category: string | null;
  workType: string | null;
  page: number;
}

export const procedures = (orgId: string) => ['orgs', orgId, 'procedures'] as const;
const draftKey = (orgId: string, id: string) => [...procedures(orgId), id, 'draft'] as const;

const readDraft = (orgId: string, id: string, signal?: AbortSignal) => (
  unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/draft', { params: { path: { orgId, id } }, ...(signal && { signal }) }))
);

export function useProcedures({ search, state, sector, subSector, category, workType, page }: ProcedureFilter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(state && STATE_QUERIES[state]),
    ...(sector && { sector }),
    ...(subSector.trim() && { subSector: subSector.trim() }),
    ...(category && { assetCategoryId: category }),
    ...(workType && { workTypeId: workType }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...procedures(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useProcedure(id: string, isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...procedures(orgId), id, 'one'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}', { params: { path: { orgId, id } }, signal })),
    enabled: isNeeded,
  });
}

/** The draft with the faults that the server has found in it. */
export function useDraft(id: string, isNeeded = true) {
  const orgId = useOrgId();
  return useQuery({ queryKey: draftKey(orgId, id), queryFn: ({ signal }) => readDraft(orgId, id, signal), enabled: isNeeded });
}

/** Reads the draft again from the server, past everything that is known already. */
export function useReadDraft(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.fetchQuery({ queryKey: draftKey(orgId, id), queryFn: () => readDraft(orgId, id), staleTime: 0 });
}

export function useVersions(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...procedures(orgId), id, 'versions', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/versions', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** A procedure with the number of its newest published version. */
export type ProcedureEntry = Entry & { title: string; number: number };

/** Titles can repeat, so the code stands in front. */
export const procedureLabel = ({ code, title }: { code: string; title: string }) => `${code} ${title}`;

export const procedureEntry = ({ id, code, title }: { id: string; code: string; title: string }, number: number): ProcedureEntry => (
  { id, label: procedureLabel({ code, title }), title, number }
);

/** All published versions, for a choice between them. */
export function useAllVersions(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...procedures(orgId), id, 'all-versions'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/versions', { params: { path: { orgId, id: id ?? '' }, query }, signal }))
    )),
    enabled: id !== null,
  });
}

/** One published version. It never changes. */
export function useVersion(id: string, number: number | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...procedures(orgId), id, 'version', number],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/procedures/{id}/versions/{number}', {
      params: { path: { orgId, id, number: number ?? 0 } }, signal,
    })),
    enabled: number !== null,
    staleTime: Infinity,
  });
}

export function useRefreshProcedures() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: procedures(orgId) });
}

/** What is tried out: the draft of a procedure, one of its versions, or a version of a ready form. */
export type Tried = { id: string; number: number | null } | { readyForm: string; version: number };

/** The evaluation of the server for some answers. Nothing is stored by it. */
export function useEvaluation(tried: Tried, answers: Schemas['ProcedureAnswer'][]) {
  const orgId = useOrgId();
  const body = { answers };
  const evaluate = (signal: AbortSignal) => {
    if ('readyForm' in tried) {
      return api.POST('/api/v1/orgs/{orgId}/procedure-gallery/{code}/preview', { params: { path: { orgId, code: tried.readyForm } }, body, signal });
    }

    const { id, number } = tried;
    return number === null
      ? api.POST('/api/v1/orgs/{orgId}/procedures/{id}/draft/preview', { params: { path: { orgId, id } }, body, signal })
      : api.POST('/api/v1/orgs/{orgId}/procedures/{id}/versions/{number}/preview', { params: { path: { orgId, id, number } }, body, signal });
  };
  return useQuery({
    queryKey: [...procedures(orgId), 'evaluation', tried, answers],
    queryFn: ({ signal }) => unwrap(evaluate(signal)),
    placeholderData: keepPreviousData,
  });
}

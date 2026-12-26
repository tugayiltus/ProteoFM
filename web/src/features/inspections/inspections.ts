import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { accountKey, isSessionEnd } from '../../api/queries';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { isAllowedSomewhere, type Account } from '../../api/session';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';
import type { WorkOrderDetails } from '../workOrders/workOrders';

type Schemas = components['schemas'];

export type InspectionItem = Schemas['InspectionItem'];
export type InspectionDetails = Schemas['InspectionDetails'];
export type InspectionStatus = Schemas['InspectionStatus'];
export type Evidence = Schemas['InspectionEvidenceItem'];
export type NewInspection = Schemas['NewInspection'];

/** What the list can be narrowed to. A late one is open too. */
export const INSPECTION_STATES = ['Open', 'Late', 'HandedIn', 'Cancelled'] as const;
export type InspectionState = (typeof INSPECTION_STATES)[number];

export const STATUS_COLORS = { Open: 'info', HandedIn: 'success', Cancelled: 'neutral' } as const satisfies Record<InspectionStatus, string>;

export const INSPECTIONS_ADDRESS = '/inspections';
export const NEW_INSPECTION_ADDRESS = '/inspections/new';
export const inspectionAddress = (id: string) => `/inspections/${id}`;

/** Whoever chooses a procedure needs the library, and that is open to planners. The server lets a technician begin one, but offers no list. */
export const canPlanInspections = (account: Account) => isAllowedSomewhere(account, 'ManageWorkOrders');
/** Whoever plans begins one for somebody, and a technician one for themself. Nobody else sees work orders. */
export const canBeginInspections = (account: Account) => isAllowedSomewhere(account, 'ViewWorkOrders');

const root = (orgId: string) => ['inspections', orgId] as const;
const oneKey = (orgId: string, id: string) => [...root(orgId), 'one', id] as const;

interface Filter { mine: boolean; state: InspectionState | null; site: string | null; page: number }

export function useInspections({ mine, state, site, page }: Filter) {
  const orgId = useOrgId();
  const query = { ...(mine && { mine }), ...(state && { state }), ...(site && { facilityId: site }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspections', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The inspections of one piece of work, the newest first. Work that comes back gets another one. */
export function useWorkInspections({ id, procedure }: WorkOrderDetails) {
  const orgId = useOrgId();
  const query = { workOrderId: id, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'work', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspections', { params: { path: { orgId }, query }, signal })),
    enabled: procedure !== null,
  });
}

/** The answers of the server can overtake each other. An older one never takes the place of a newer one. */
const newest = (old: InspectionDetails | undefined, next: InspectionDetails) => (old && old.version > next.version ? old : next);

/** One inspection. It is read again and again while the check of a file runs. */
export function useInspection(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useQuery({
    queryKey: oneKey(orgId, id),
    queryFn: async ({ signal }) => {
      const next = await unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/{id}', { params: { path: { orgId, id } }, signal }));
      return newest(client.getQueryData(oneKey(orgId, id)), next);
    },
    refetchInterval: ({ state }) => pauseWhileChecked(
      state.data?.evidence.filter(({ removedAt }) => removedAt === null).map(({ file }) => file?.scanState ?? null),
    ),
  });
}

/** The questions of the version that the inspection keeps. They never change. */
export function useInspectionForm(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'form', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/{id}/procedure', { params: { path: { orgId, id } }, signal })),
    staleTime: Infinity,
  });
}

export type Send = (headers: Record<string, string>) => Promise<InspectionDetails>;

/** Changes one inspection. What the server answers counts at once, and a repeat of the same change counts once. */
export function useInspectionChanges(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const keep = (next: InspectionDetails): InspectionDetails => {
    const details = newest(client.getQueryData(oneKey(orgId, id)), next);
    client.setQueryData(oneKey(orgId, id), details);
    return details;
  };
  const read = async () => keep(await unwrap(api.GET('/api/v1/orgs/{orgId}/inspections/{id}', { params: { path: { orgId, id } } })));
  /** `content` names the change. The same content is the same change until the server has confirmed it. */
  const send = async (content: readonly unknown[], change: Send): Promise<InspectionDetails> => {
    let answer: InspectionDetails | undefined;
    try {
      await sendOnce([orgId, id, ...content], async (headers) => {
        answer = await change(headers);
      });
      // The first try had arrived, so its result has to be read.
      return answer ? keep(answer) : await read();
    } catch (error) {
      if (isSessionEnd(error)) {
        client.setQueryData(accountKey, null);
      }

      throw error;
    }
  };
  return { orgId, read, send };
}

/** Begins an inspection of work, or plans one that stands alone. Without an id the first try had arrived. */
export function useCreateInspection() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return async (body: NewInspection): Promise<string | null> => {
    let id: string | null = null;
    await sendOnce([orgId, 'new inspection', body], async (headers) => {
      const answer = await unwrap(api.POST('/api/v1/orgs/{orgId}/inspections', { params: { path: { orgId } }, body, headers }));
      id = answer.id;
    });
    await client.invalidateQueries({ queryKey: root(orgId) });
    return id;
  };
}

export const isPhoto = ({ contentType }: Pick<Schemas['FileItem'], 'contentType'>) => contentType.startsWith('image/');

export type QuestionForm = Schemas['PublishedProcedureDetail'];

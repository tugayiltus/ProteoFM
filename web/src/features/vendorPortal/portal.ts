import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { fileBody } from '../files/files';

type Schemas = components['schemas'];
export type PortalJob = Schemas['VendorPortalJob'];
export type PortalOrder = Schemas['PortalOrder'];
export type PortalFile = Schemas['VendorPortalFile'];

/** What an order asks of the vendor. The steps inside the organization look the same, because the vendor reads the same words for them. */
export const PORTAL_ORDER_COLORS = {
  Draft: 'neutral', Submitted: 'neutral', Approved: 'neutral', Rejected: 'neutral', Sent: 'warning', Accepted: 'info', Declined: 'error',
  PartlyReceived: 'info', Received: 'success', Closed: 'neutral',
} as const satisfies Record<Schemas['PurchaseOrderState'], string>;

export const PORTAL_ADDRESS = '/vendor/jobs';
export const PORTAL_ORDERS_ADDRESS = '/vendor/orders';
export const portalOrderAddress = (id: string) => `${PORTAL_ORDERS_ADDRESS}/${id}`;
export const portalJobAddress = (id: string) => `${PORTAL_ADDRESS}/${id}`;

/** A job can be cancelled and an access can end at any time, so an open page asks again. */
const REREAD_MS = 60_000;
/** What was read is dropped with the page. A job that is gone must not come back from the memory of the browser. */
const LIVE = { gcTime: 0, staleTime: 0, refetchInterval: REREAD_MS } as const;

const NOT_ALLOWED = 403;
const NOT_FOUND = 404;

/** Whether the server no longer shows the job or the order to this person. */
export const isGone = (error: unknown) => error instanceof ApiError && (error.status === NOT_ALLOWED || error.status === NOT_FOUND);

const root = (orgId: string) => ['vendor portal', orgId] as const;

export const portalFileAddress = (orgId: string, id: string, fileId: string) => (
  `/api/v1/orgs/${orgId}/vendor-portal/jobs/${id}/files/${fileId}/content`
);

export function usePortalJobs(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    ...LIVE,
    queryKey: [...root(orgId), 'list', page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/vendor-portal/jobs', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function usePortalJob(id: string) {
  const orgId = useOrgId();
  return useQuery({
    ...LIVE,
    queryKey: [...root(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/vendor-portal/jobs/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** What the vendor does with a job. Afterwards the page reads the job again, also after a refusal, which can mean that the job is gone. */
export function usePortalChanges(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: root(orgId) });
  const path = { orgId, id };
  return {
    refresh,
    report: async (body: Schemas['NewVendorPortalUpdate']) => {
      try {
        await sendOnce(['vendor portal', orgId, id, body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-portal/jobs/{id}/updates', { params: { path }, headers, body }))
        ));
      } finally {
        await refresh();
      }
    },
    upload: (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-portal/jobs/{id}/files', {
      params: { path, query: { name: file.name } }, ...fileBody(file),
    })).finally(refresh),
  };
}

export function usePortalOrders(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    ...LIVE,
    queryKey: [...root(orgId), 'orders', page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/vendor-portal/orders', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function usePortalOrder(id: string) {
  const orgId = useOrgId();
  return useQuery({
    ...LIVE,
    queryKey: [...root(orgId), 'order', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/vendor-portal/orders/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** The answer of the vendor to an order. As with the jobs, the page reads it again also after a refusal. */
export function usePortalOrderChanges(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: root(orgId) });
  return {
    refresh,
    answer: async (body: Schemas['VendorAnswer']) => {
      try {
        await sendOnce(['vendor portal order', orgId, id, body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/vendor-portal/orders/{id}/updates', { params: { path: { orgId, id } }, headers, body }))
        ));
      } finally {
        await refresh();
      }
    },
  };
}

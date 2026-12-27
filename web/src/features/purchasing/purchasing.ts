import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import type { Account } from '../../api/session';
import { isAllowedSomewhere } from '../../api/session';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { useRefreshStock } from '../parts/parts';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type PurchaseNeed = Schemas['PurchaseNeed'];
export type PurchaseQueue = Schemas['PurchaseQueueItem'];
export type ComparedOffer = Schemas['ComparedOffer'];
export type SupplierOffer = Schemas['SupplierOfferItem'];
export type PurchasePrice = Schemas['PurchasePrice'];
export type PurchaseRequest = Schemas['PurchaseRequestItem'];

export const REQUEST_STATES = ['Open', 'Ordered', 'Cancelled'] as const satisfies readonly Schemas['PurchaseRequestState'][];
export const QUEUE_KINDS = ['General', 'Maintenance', 'Production'] as const satisfies readonly Schemas['PurchaseQueueKind'][];
export const REQUEST_COLORS = { Open: 'warning', Ordered: 'info', Cancelled: 'neutral' } as const satisfies Record<Schemas['PurchaseRequestState'], string>;

export const PURCHASING_ADDRESS = '/purchasing';
export const QUEUES_ADDRESS = `${PURCHASING_ADDRESS}/queues`;
export const COMPARISON_ADDRESS = `${PURCHASING_ADDRESS}/comparison`;
export const OFFERS_ADDRESS = `${PURCHASING_ADDRESS}/offers`;
export const NEW_OFFER_ADDRESS = `${OFFERS_ADDRESS}/new`;
export const requestsOfPartAddress = (partId: string) => `${PURCHASING_ADDRESS}?part=${partId}`;
export const requestsOfWorkAddress = (workOrderId: string) => `${PURCHASING_ADDRESS}?work=${workOrderId}`;

/** Whether the person sees requests at all. */
export const canSeeRequests = (account: Account) => (
  isAllowedSomewhere(account, 'RequestPurchases') || isAllowedSomewhere(account, 'ApprovePurchases')
);

const given = <T extends object>(filter: T) => (
  Object.fromEntries(Object.entries(filter).filter(([, value]) => value !== null && value !== '')) as { [K in keyof T]?: NonNullable<T[K]> }
);

const root = (orgId: string) => ['orgs', orgId, 'purchasing'] as const;

/** Reads the purchases again, and the stock with them, because what was bought shows there and on the page of the work. */
export function useRefreshPurchases() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refreshStock = useRefreshStock();
  return async () => {
    await Promise.all([client.invalidateQueries({ queryKey: root(orgId) }), refreshStock()]);
  };
}

/** The purchase queues of the sites that the person may see. */
export function usePurchaseQueues() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'queues'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-queues', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

export interface RequestFilter {
  state: Schemas['PurchaseRequestState'] | null; queueId: string | null; partId: string | null; workOrderId: string | null;
}

export function usePurchaseRequests(filter: RequestFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'requests', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-requests', { params: { path: { orgId }, query }, signal })),
  });
}

/** The valid offers for a quantity of a part, the best one first. */
export function useComparison(query: { facilityId: string; partId: string; quantity: number } | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'comparison', query],
    enabled: query !== null,
    queryFn: ({ signal }) => (query === null
      ? null
      : unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-comparisons', { params: { path: { orgId }, query }, signal }))),
  });
}

export function useSupplierOffers(filter: { vendorId: string | null; partId: string | null; isWithdrawn: boolean }, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'offers', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/supplier-offers', { params: { path: { orgId }, query }, signal })),
  });
}

/** What the work still lacks. It stands beside the parts of the work, so a change of those reads it again. */
export function usePurchaseNeeds(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'parts', 'purchase needs', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/purchase-needs', { params: { path: { orgId, id } }, signal })),
  });
}

/** The changes of the purchases. Each one counts once, however often the person tries, and the pages read the new state afterwards. */
export function usePurchaseChanges() {
  const orgId = useOrgId();
  const refresh = useRefreshPurchases();
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    try {
      await sendOnce(['purchasing', orgId, what, body], request);
    } catch (error) {
      // The refusal can mean that the page is old.
      void refresh();
      throw error;
    }

    await refresh();
  };
  const all = { path: { orgId } };
  const one = (id: string) => ({ path: { orgId, id } });
  return {
    addQueue: (body: Schemas['NewPurchaseQueueContent']) => send('add queue', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-queues', { params: all, headers, body }))
    )),
    changeQueue: (id: string, body: Schemas['PurchaseQueueUpdate']) => send(`change queue ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/purchase-queues/{id}', { params: one(id), headers, body }))
    )),
    request: (body: Schemas['NewPurchaseRequest']) => send('request', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-requests', { params: all, headers, body }))
    )),
    addOffer: (body: Schemas['NewSupplierOffer']) => send('add offer', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/supplier-offers', { params: all, headers, body }))
    )),
    withdrawOffer: (id: string, version: number) => send(`withdraw offer ${id}`, { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/supplier-offers/{id}/withdraw', { params: one(id), headers, body: { version } }))
    )),
    cancelRequest: (id: string, body: Schemas['PurchaseRequestCancellation']) => send(`cancel request ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-requests/{id}/cancel', { params: one(id), headers, body }))
    )),
  };
}

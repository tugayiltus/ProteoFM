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
export type Order = Schemas['PurchaseOrderItem'];
export type OrderDetails = Schemas['PurchaseOrderDetails'];
export type OrderVersion = Schemas['PurchaseOrderVersionItem'];
export type OrderLine = OrderVersion['lines'][number];
export type OrderUpdate = Schemas['PurchaseOrderUpdateItem'];
export type OrderContent = Omit<Schemas['PurchaseOrderChange'], 'version'>;
export type Receipt = Schemas['PurchaseReceiptItem'];
export type VendorAnswer = Schemas['VendorAnswer'];
export type AnswerKind = Schemas['PurchaseUpdateKind'];
export type PurchaseRequest = Schemas['PurchaseRequestItem'];

export const REQUEST_STATES = ['Open', 'Ordered', 'Cancelled'] as const satisfies readonly Schemas['PurchaseRequestState'][];
export const QUEUE_KINDS = ['General', 'Maintenance', 'Production'] as const satisfies readonly Schemas['PurchaseQueueKind'][];
export const REQUEST_COLORS = { Open: 'warning', Ordered: 'info', Cancelled: 'neutral' } as const satisfies Record<Schemas['PurchaseRequestState'], string>;

export const ORDER_STATES = [
  'Draft', 'Submitted', 'Approved', 'Rejected', 'Sent', 'Accepted', 'Declined', 'PartlyReceived', 'Received', 'Closed',
] as const satisfies readonly Schemas['PurchaseOrderState'][];
export const ORDER_COLORS = {
  Draft: 'neutral', Submitted: 'warning', Approved: 'info', Rejected: 'error', Sent: 'info', Accepted: 'info', Declined: 'error',
  PartlyReceived: 'warning', Received: 'success', Closed: 'neutral',
} as const satisfies Record<Schemas['PurchaseOrderState'], string>;

export const PURCHASING_ADDRESS = '/purchasing';
export const QUEUES_ADDRESS = `${PURCHASING_ADDRESS}/queues`;
export const COMPARISON_ADDRESS = `${PURCHASING_ADDRESS}/comparison`;
export const OFFERS_ADDRESS = `${PURCHASING_ADDRESS}/offers`;
export const NEW_OFFER_ADDRESS = `${OFFERS_ADDRESS}/new`;
export const ORDERS_ADDRESS = `${PURCHASING_ADDRESS}/orders`;
export const NEW_ORDER_ADDRESS = `${ORDERS_ADDRESS}/new`;
export const orderAddress = (id: string) => `${ORDERS_ADDRESS}/${id}`;
export const editOrderAddress = (id: string) => `${orderAddress(id)}/edit`;
/** Leads from a request to the prices, and from there or directly to an order that takes the request. */
const withRequest = (address: string, { id, facilityId, partId, quantity, vendor }: PurchaseRequest) => `${address}?${new URLSearchParams({
  site: facilityId, part: partId, quantity: String(quantity), request: id, ...(vendor && { vendor: vendor.id }),
})}`;
export const compareRequestAddress = (request: PurchaseRequest) => withRequest(COMPARISON_ADDRESS, request);
export const orderRequestAddress = (request: PurchaseRequest) => withRequest(NEW_ORDER_ADDRESS, request);
export const requestsOfPartAddress = (partId: string) => `${PURCHASING_ADDRESS}?part=${partId}`;
export const requestsOfWorkAddress = (workOrderId: string) => `${PURCHASING_ADDRESS}?work=${workOrderId}`;
/** Opens the request with this part filled in. Nothing is sent before the person says so. */
export const askForPartAddress = ({ partId, facilityId, quantity, workOrderId }: {
  partId: string; facilityId: string; quantity: number; workOrderId?: string;
}) => `${PURCHASING_ADDRESS}?${new URLSearchParams({
  ...(workOrderId && { work: workOrderId }), ask: partId, site: facilityId, quantity: String(quantity),
})}`;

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
  state: Schemas['PurchaseRequestState'] | null; queueId: string | null; partId: string | null; workOrderId: string | null; facilityId?: string;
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

export interface OrderFilter {
  state: Schemas['PurchaseOrderState'] | null; facilityId: string | null; vendorId: string | null; queueId: string | null;
}

export function useOrders(filter: OrderFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'orders', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-orders', { params: { path: { orgId }, query }, signal })),
  });
}

/** Every order of the site that the person sees, for a choice. */
export function useOrdersOf(facilityId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'orders of', facilityId],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-orders', { params: { path: { orgId }, query: { facilityId, ...page } }, signal }))
    )),
  });
}

export function useOrder(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'order', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/purchase-orders/{id}', { params: { path: { orgId, id } }, signal })),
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
    /** Gives the id of the new order, or nothing when a repeat only confirms the first try. */
    addOrder: async (body: Schemas['NewPurchaseOrder']) => {
      const made: string[] = [];
      await send('add order', body, async (headers) => {
        made.push((await unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders', { params: all, headers, body }))).order.id);
      });
      return made[0];
    },
    changeOrder: (id: string, body: Schemas['PurchaseOrderChange']) => send(`change order ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/purchase-orders/{id}', { params: one(id), headers, body }))
    )),
    submitOrder: (id: string, version: number) => send(`submit order ${id}`, { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/submit', { params: one(id), headers, body: { version } }))
    )),
    approveOrder: (id: string, version: number) => send(`approve order ${id}`, { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/approve', { params: one(id), headers, body: { version } }))
    )),
    rejectOrder: (id: string, body: Schemas['PurchaseOrderReason']) => send(`reject order ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/reject', { params: one(id), headers, body }))
    )),
    reviseOrder: (id: string, version: number) => send(`revise order ${id}`, { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/revise', { params: one(id), headers, body: { version } }))
    )),
    sendOrder: (id: string, version: number) => send(`send order ${id}`, { version }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/send', { params: one(id), headers, body: { version } }))
    )),
    answerOrder: (id: string, body: VendorAnswer) => send(`answer order ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/vendor-answer', { params: one(id), headers, body }))
    )),
    cancelOrder: (id: string, body: Schemas['PurchaseOrderReason']) => send(`cancel order ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/cancel', { params: one(id), headers, body }))
    )),
    receiveOrder: (id: string, body: Schemas['NewPurchaseReceipt']) => send(`receive order ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-orders/{id}/receive', { params: one(id), headers, body }))
    )),
    returnGoods: (id: string, body: Schemas['NewPurchaseReturn']) => send(`return receipt ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-receipts/{id}/return', { params: one(id), headers, body }))
    )),
    reverseReceipt: (id: string, body: Schemas['PurchaseOrderReason']) => send(`reverse receipt ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-receipts/{id}/reverse', { params: one(id), headers, body }))
    )),
    cancelRequest: (id: string, body: Schemas['PurchaseRequestCancellation']) => send(`cancel request ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/purchase-requests/{id}/cancel', { params: one(id), headers, body }))
    )),
  };
}

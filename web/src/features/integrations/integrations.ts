import type { BadgeProps } from '@astryxdesign/core/Badge';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { workforceRoot } from '../workforce/workforce';

type Schemas = components['schemas'];
export type ConnectorItem = Schemas['ConnectorItem'];
export type IntegrationScope = Schemas['IntegrationScope'];
export type IssuedKey = Schemas['IssuedKey'];
export type InboxKind = Schemas['InboxKind'];
export type InboxDifferences = Schemas['InboxDifferences'];
export type InboxDifference = Schemas['InboxDifference'];
export type InboxItem = Schemas['InboxItem'];
export type DeliveryItem = Schemas['DeliveryItem'];
export type OutsidePersonItem = Schemas['OutsidePersonItem'];
export type SkuReviewItem = Schemas['SkuReviewItem'];
/** What a person can do with an entry in the queue of errors. */
export type EntryDecision = 'replay' | 'dismiss';

export const INTEGRATIONS_ADDRESS = '/integrations';
export const INBOX_ADDRESS = '/integrations/events';
export const DELIVERIES_ADDRESS = '/integrations/deliveries';
export const REVIEWS_ADDRESS = '/integrations/sku-reviews';
export const PEOPLE_ADDRESS = '/integrations/people';
/** What waits for a decision, which is what a person comes for. */
export const OPEN_REVIEWS_ADDRESS = `${REVIEWS_ADDRESS}?state=Open`;
export const connectionAddress = (id: string) => `/integrations/${id}`;

/** The name of the filter in the address of the lists. */
export const CONNECTION_FILTER = 'connection';
/** The entries of a connection that wait for a decision. */
export const failedEntriesAddress = (id: string) => `${INBOX_ADDRESS}?${new URLSearchParams({ state: 'Failed', [CONNECTION_FILTER]: id })}`;
export const messagesOfAddress = (id: string) => `${DELIVERIES_ADDRESS}?${new URLSearchParams({ [CONNECTION_FILTER]: id })}`;

export const INBOX_TONES: Readonly<Record<InboxItem['state'], BadgeProps['variant']>> = {
  Failed: 'error', OutOfOrder: 'neutral', Applied: 'success', Dismissed: 'neutral',
};
export const INBOX_STATES: readonly InboxItem['state'][] = ['Failed', 'OutOfOrder', 'Applied', 'Dismissed'];
export const DELIVERY_TONES: Readonly<Record<DeliveryItem['state'], BadgeProps['variant']>> = {
  Failed: 'error', Waiting: 'info', Sent: 'success',
};
export const DELIVERY_STATES: readonly DeliveryItem['state'][] = ['Failed', 'Waiting', 'Sent'];

export const REVIEW_TONES: Readonly<Record<SkuReviewItem['state'], BadgeProps['variant']>> = {
  Open: 'warning', Mapped: 'success', Dismissed: 'neutral', Resolved: 'neutral',
};
export const REVIEW_STATES: readonly SkuReviewItem['state'][] = ['Open', 'Mapped', 'Dismissed', 'Resolved'];

/** In the order of the form: what a system reads, then what it sends, then what it gets booked. */
export const SCOPES: readonly IntegrationScope[] = [
  'ReadDatasets', 'ReadCosts', 'SendOrders', 'SendParts', 'SendSamples', 'SendMachineEvents', 'SendPeople', 'BookCosts',
];

/** The records that a connection may send, by its scopes. */
const SENT_KINDS: Readonly<Partial<Record<IntegrationScope, readonly InboxKind[]>>> = {
  SendOrders: ['Order'], SendParts: ['Catalog', 'Stock'], SendPeople: ['Availability', 'Certificate'],
};
export const kindsOf = (scopes: readonly IntegrationScope[]) => scopes.flatMap((scope) => SENT_KINDS[scope] ?? []);

/** The events that a person can choose. The test message has a button of its own. */
export const TOLD_EVENTS: readonly Schemas['WebhookEvent'][] = ['OrderSent', 'OrderCancelled'];

export const SYNC_NUMBERS = ['applied', 'repeated', 'outOfOrder', 'failed', 'skipped'] as const satisfies readonly (keyof Schemas['SyncResult'])[];

/** The server takes 1 to 366 days. There is no key without an end. */
export const KEY_DAYS = [30, 90, 180, 365];
export const USUAL_KEY_DAYS = '180';

export const CONNECTION_TONES: Readonly<Record<ConnectorItem['status'], BadgeProps['variant']>> = {
  Active: 'success', Expired: 'warning', Revoked: 'neutral',
};

/** When the connection ends or ended. A closed one ended on the day of closing, whatever its key says. */
export const endOf = ({ revokedAt, validUntil }: ConnectorItem) => revokedAt ?? validUntil;

const integrationRoot = (orgId: string) => ['orgs', orgId, 'integrations'] as const;

export function useConnections(page: number) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'connections', page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors', {
      params: { path: { orgId }, query: { page, pageSize: PAGE_SIZE } }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

export function useConnection(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'connection', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Every connection, for a filter by name. */
export function useAllConnections() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'all connections'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/connectors', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

interface RecordFilter<S> { state: S | null; connectorId: string | null; page: number }

const queryOf = <S>({ state, connectorId, page }: RecordFilter<S>) => ({
  ...(state && { state }), ...(connectorId && { connectorId }), page, pageSize: PAGE_SIZE,
});

export function useEntries(filter: RecordFilter<InboxItem['state']>) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'entries', filter],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/events', { params: { path: { orgId }, query: queryOf(filter) }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useEntry(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'entry', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/events/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Replays or dismisses an entry. Whatever the answer is, the page reads it again, so a next decision knows the new state. */
export function useDecideEntry(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  return async (decision: EntryDecision, version: number) => {
    const request = { params: { path: { orgId, id } }, body: { version } };
    try {
      return await unwrap(decision === 'replay'
        ? api.POST('/api/v1/orgs/{orgId}/integrations/events/{id}/replay', request)
        : api.POST('/api/v1/orgs/{orgId}/integrations/events/{id}/dismiss', request));
    } finally {
      await refresh();
    }
  };
}

export function useDeliveries(filter: RecordFilter<DeliveryItem['state']>) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'deliveries', filter],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/deliveries', { params: { path: { orgId }, query: queryOf(filter) }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useDelivery(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'delivery', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/deliveries/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Puts a failed message into the queue again. */
export function useSendAgain(id: string) {
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  return async (version: number) => {
    try {
      return await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/deliveries/{id}/replay', { params: { path: { orgId, id } }, body: { version } }));
    } finally {
      await refresh();
    }
  };
}

const reviewsKey = (orgId: string) => [...integrationRoot(orgId), 'reviews'] as const;

export function useReviews(state: SkuReviewItem['state'] | null, page: number) {
  const orgId = useOrgId();
  const query = { ...(state && { state }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...reviewsKey(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/sku-reviews', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The part that a person named for the number of the other system, or none when nobody needs that number. */
export type ReviewDecision = { partId: string } | null;

const NOT_FOUND = 404;

/**
 * Decides about a number. When it changed since it was opened, nothing is decided: the answer is the number as it is now, and the
 * person decides again.
 */
export function useDecideReview() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = useRefreshIntegrations();
  const send = ({ id, version }: SkuReviewItem, decision: ReviewDecision) => {
    const params = { path: { orgId, id } };
    return unwrap(decision
      ? api.POST('/api/v1/orgs/{orgId}/integrations/sku-reviews/{id}/map', { params, body: { version, partId: decision.partId } })
      : api.POST('/api/v1/orgs/{orgId}/integrations/sku-reviews/{id}/dismiss', { params, body: { version } }));
  };
  /** The number as it is now, or null when it is gone. */
  const readNow = async (id: string) => {
    try {
      return await unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/sku-reviews/{id}', { params: { path: { orgId, id } } }));
    } catch (error) {
      if (error instanceof ApiError && error.status === NOT_FOUND) {
        return null;
      }

      throw error;
    }
  };
  const showInLists = (now: SkuReviewItem) => client.setQueriesData<Schemas['PageOfSkuReviewItem']>({ queryKey: reviewsKey(orgId) }, (page) => (
    page && { ...page, items: page.items.map((item) => (item.id === now.id ? now : item)) }
  ));
  return async (review: SkuReviewItem, decision: ReviewDecision) => {
    let isListRight = false;
    try {
      return { review: await send(review, decision), isStale: false };
    } catch (error) {
      const now = isConflict(error) ? await readNow(review.id) : null;
      if (!now) {
        throw error;
      }

      // In the same state the number keeps its place in the lists. With another state it can belong to another filter.
      if (now.state === review.state) {
        showInLists(now);
        isListRight = true;
      }

      return { review: now, isStale: true };
    } finally {
      if (!isListRight) {
        await refresh();
      }
    }
  };
}

/** Which member each number of an outside system stands for. */
export function useMatches(sourceSystem: string | null, page: number) {
  const orgId = useOrgId();
  const query = { ...(sourceSystem && { sourceSystem }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'people', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/people', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useMatchPerson() {
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  return async (body: Schemas['NewOutsidePerson']) => {
    await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/people', { params: { path: { orgId } }, body }));
    await refresh();
  };
}

/** Takes a match away, with everything that came for it. Whatever the answer is, the list is read again. */
export function useRemoveMatch() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const refresh = useRefreshIntegrations();
  return async (id: string) => {
    try {
      await unwrap(api.DELETE('/api/v1/orgs/{orgId}/integrations/people/{id}', { params: { path: { orgId, id } } }));
      // The absences from outside are gone too.
      await client.invalidateQueries({ queryKey: workforceRoot(orgId) });
    } finally {
      await refresh();
    }
  };
}

/** Closes a connection for good. Whatever the answer is, the page reads the connection again. */
export function useCloseConnection() {
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  return async ({ id, version }: ConnectorItem) => {
    try {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/connectors/{id}/revoke', { params: { path: { orgId, id } }, body: { version } }));
    } finally {
      await refresh();
    }
  };
}

/** Changes where the messages go. The answer can hold a new secret, so it goes back to the caller only. */
export function useChangeWebhook() {
  const orgId = useOrgId();
  return (id: string, body: Schemas['WebhookChange']) =>
    unwrap(api.PUT('/api/v1/orgs/{orgId}/integrations/connectors/{id}/webhook', { params: { path: { orgId, id } }, body }));
}

/** How many entries of a connection failed and wait for a decision. */
export function useFailedCount(connectorId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...integrationRoot(orgId), 'failed', connectorId],
    queryFn: async ({ signal }) => (await unwrap(api.GET('/api/v1/orgs/{orgId}/integrations/events', {
      params: { path: { orgId }, query: { connectorId, state: 'Failed', pageSize: 1 } }, signal,
    }))).total,
  });
}

/** Reads everything of the outside systems again. A decision on one page changes the numbers of the others. */
export function useRefreshIntegrations() {
  const client = useQueryClient();
  const orgId = useOrgId();
  return () => client.invalidateQueries({ queryKey: integrationRoot(orgId) });
}

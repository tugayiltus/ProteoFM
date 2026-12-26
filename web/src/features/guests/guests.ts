import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type GuestLinkItem = Schemas['GuestLinkItem'];
export type CreatedGuestLink = Schemas['CreatedGuestLink'];
export type GuestPlace = Schemas['GuestPlace'];
export type GuestService = Schemas['GuestServiceItem'];
export type GuestReceipt = Schemas['GuestReceipt'];

const SEND_KEY_BYTES = 32;
const HEX = 16;

/** Names one request. Sending it again with the same key never makes a second one. */
export const newSendKey = () => (
  Array.from(crypto.getRandomValues(new Uint8Array(SEND_KEY_BYTES)), (byte) => byte.toString(HEX).padStart(2, '0')).join('')
);

/** Reads the key after the #, the part of an address that browsers never send to a server. */
export const readKey = (hash: string) => new URLSearchParams(hash.slice(1)).get('key') ?? undefined;
export const statusAddress = (key: string) => `/guest/requests/status#key=${encodeURIComponent(key)}`;

/** Where a link leads and what can be asked for there. The code travels in the body. */
export const guestPlace = (code: string) => ({
  queryKey: ['guest', 'place', code],
  queryFn: () => unwrap(api.POST('/api/v1/guest/requests/preview', { body: { code } })),
  // A form must not change while somebody fills it in. The answer to the request says when it is too old.
  staleTime: Infinity,
});

export const useGuestStatus = (key: string) => useQuery({
  queryKey: ['guest', 'status', key],
  queryFn: ({ signal }) => unwrap(api.POST('/api/v1/guest/requests/status', { body: { key }, signal })),
});

const root = (orgId: string) => ['orgs', orgId, 'guest-links'] as const;

export function useGuestLinks(page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'list', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/guest-links', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The services that a link of this site can offer. */
export function useGuestServices(facilityId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'services', facilityId],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/guest-links/services', {
      params: { path: { orgId }, query: { facilityId } }, signal,
    })),
    enabled: facilityId !== '',
  });
}

export function useRefreshGuestLinks() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: root(orgId) });
}

import { keepPreviousData, useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedSomewhere, type Account } from '../../api/session';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { PEOPLE_PAGE_SIZE } from '../members/members';

export type ConversationItem = components['schemas']['ConversationItem'];
export type ConversationPerson = components['schemas']['ConversationPerson'];
export type ConversationTarget = components['schemas']['ConversationTarget'];
export type FileItem = components['schemas']['FileItem'];
export type MessageItem = components['schemas']['MessageItem'];

export const MESSAGES_ADDRESS = '/messages';
export const conversationAddress = (id: string) => `${MESSAGES_ADDRESS}/${id}`;

/** Messages are for the people who work here. Whoever only asks for work writes through the request. */
export const canUseMessages = (account: Account) => isAllowedSomewhere(account, 'ViewWorkOrders');

export const messagesRoot = (orgId: string) => ['orgs', orgId, 'messages'] as const;
const listKey = (orgId: string) => [...messagesRoot(orgId), 'conversations'] as const;
/** Everything that is known about one conversation, also what the person has written and not sent yet. */
export const conversationKey = (orgId: string, id: string) => [...messagesRoot(orgId), 'conversation', id] as const;

export const refreshConversations = (client: QueryClient, orgId: string) => client.invalidateQueries({ queryKey: listKey(orgId) });

const NOT_FOUND = 404;
const FORBIDDEN = 403;

/** The person does not take part any more. The server does not say whether the conversation still exists. */
export const isClosed = (error: unknown) => error instanceof ApiError && (error.status === NOT_FOUND || error.status === FORBIDDEN);

/** The conversations of the signed-in person, the one with the latest message first. */
export function useConversations(search: string, page: number) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...listKey(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/conversations', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

export function useConversation(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...conversationKey(orgId, id), 'details'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/{id}', { params: { path: { orgId, id } }, signal })),
  });
}

/** Who can be written to. */
export function useMessagingPeople(search: string, page: number) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), page, pageSize: PEOPLE_PAGE_SIZE };
  return useQuery({
    queryKey: [...messagesRoot(orgId), 'people', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/people', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The departments of the person. Each has one conversation. */
export function useMessagingDepartments() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...messagesRoot(orgId), 'departments'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/departments', { params: { path: { orgId } }, signal })),
  });
}

/** Everybody who can be named in a message of this conversation. */
export function useTakingPart(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...conversationKey(orgId, id), 'names'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/{id}/people', { params: { path: { orgId, id }, query }, signal }))
    )),
  });
}

/** Opens the conversation with a person or a department. There is only one of each, so a second time leads to the same. */
export function useOpenConversation() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: ConversationTarget) => unwrap(api.POST('/api/v1/orgs/{orgId}/conversations', { params: { path: { orgId } }, body })),
    onSuccess: () => refreshConversations(client, orgId),
  });
}

export function useMute(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useMutation({
    mutationFn: (isMuted: boolean) => unwrap(api.PUT('/api/v1/orgs/{orgId}/conversations/{id}/mute', { params: { path: { orgId, id } }, body: { isMuted } })),
    onSuccess: () => Promise.all([
      client.invalidateQueries({ queryKey: [...conversationKey(orgId, id), 'details'] }), refreshConversations(client, orgId),
    ]),
  });
}

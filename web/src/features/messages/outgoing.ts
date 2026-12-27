import { skipToken, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { useOrgId, type Entry } from '../assets/assets';
import { fileBody } from '../files/files';
import type { PersonItem } from '../members/PeoplePicker';
import { conversationKey, refreshConversations, type FileItem } from './messages';
import { refreshThread } from './thread';

/** What the person writes at the moment. */
export interface Draft {
  text: string;
  people: readonly PersonItem[];
  files: readonly FileItem[];
  work: Entry | null;
}

/** A message on its way. It keeps its key, so that the server recognizes it however often it is sent. */
export interface Outgoing extends Draft { key: string; error: Error | null }

export const EMPTY_DRAFT: Draft = { text: '', people: [], files: [], work: null };
export const MOST_FILES = 10;

/** It lives beside the answers of the server: leaving the page keeps it, and the end of the conversation or signing out throws it away. */
function useBeside<T>(id: string, name: string, start: T) {
  const client = useQueryClient();
  const queryKey = [...conversationKey(useOrgId(), id), name];
  const { data = start } = useQuery<T>({ queryKey, queryFn: skipToken, gcTime: Infinity });
  return [data, (change: (now: T) => T) => client.setQueryData<T>(queryKey, (now) => change(now ?? start))] as const;
}

export const useDraft = (id: string) => useBeside<Draft>(id, 'draft', EMPTY_DRAFT);

const NONE: readonly Outgoing[] = [];

/** Sends messages one after another. Each stays visible until the server has confirmed it, and one that did not arrive can be sent again. */
export function useOutgoing(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const [outgoing, change] = useBeside(id, 'outgoing', NONE);
  const settle = (key: string, error: Error | null) => change((all) => all.map((message) => (message.key === key ? { ...message, error } : message)));
  const drop = (key: string) => change((all) => all.filter((message) => message.key !== key));
  const { mutate } = useMutation({
    scope: { id: `messages-${id}` },
    mutationFn: async ({ key, text, people, files, work }: Outgoing) => {
      const body = {
        text: text.trim(), mentions: people.map((person) => person.id), fileIds: files.map((file) => file.id), workOrderId: work?.id ?? null,
      };
      await sendOnce([orgId, id, key], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/conversations/{id}/messages', { params: { path: { orgId, id } }, body, headers }))
      ));
    },
    onSuccess: async (_, { key }) => {
      // The message takes its place in the conversation before the one on its way goes, so it never vanishes for a moment.
      await refreshThread(client, orgId, id);
      drop(key);
      await refreshConversations(client, orgId);
    },
    onError: (error, { key }) => settle(key, error),
  });
  return {
    outgoing,
    send: (draft: Draft) => {
      const message = { ...draft, key: crypto.randomUUID(), error: null };
      change((all) => [...all, message]);
      mutate(message);
    },
    sendAgain: (message: Outgoing) => {
      settle(message.key, null);
      mutate(message);
    },
    drop,
  };
}

/** Uploads a file for the message that is being written. Nobody else sees it before the message is sent. */
export function useAddFile() {
  const orgId = useOrgId();
  return useMutation({
    mutationFn: (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/messages/files', {
      params: { path: { orgId }, query: { name: file.name } }, ...fileBody(file),
    })),
  });
}

export function useRemoveFile() {
  const orgId = useOrgId();
  return useMutation({
    mutationFn: (id: string) => unwrap(api.DELETE('/api/v1/orgs/{orgId}/files/{id}', { params: { path: { orgId, id } } })),
  });
}

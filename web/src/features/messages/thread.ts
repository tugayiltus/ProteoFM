import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useEffect, useSyncExternalStore } from 'react';
import { api, unwrap } from '../../api/client';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';
import { conversationKey, refreshConversations, type MessageItem } from './messages';
import { noteRead, useLive } from './usePresenceSync';

/** The part of a conversation that is loaded, the oldest message first. */
export interface Thread {
  items: MessageItem[];
  /** The number of the latest message that the server has named. */
  last: number;
  hasOlder: boolean;
}

/** So many messages does the server give at most in one answer. */
const LARGEST_STEP = 100;
const NEXT_TRY_MS = 10_000;

const threadKey = (orgId: string, id: string) => [...conversationKey(orgId, id), 'thread'] as const;

const statesOf = (item: MessageItem) => item.files.map((file) => file.scanState);
const isUnderCheck = (item: MessageItem) => pauseWhileChecked(statesOf(item)) !== false;

/** Each message once, in the order of the numbers that the server gave. The newer reading of a message wins. */
function merge(known: readonly MessageItem[], read: readonly MessageItem[]) {
  const all = new Map([...known, ...read].map((item) => [item.sequence, item]));
  return [...all.values()].sort((one, other) => one.sequence - other.sequence);
}

/**
 * Reads the latest messages the first time, and afterwards exactly what followed the last known one, so that a gap in the connection loses nothing.
 * A message whose file is still being checked is read again with it.
 */
async function readThread(client: QueryClient, orgId: string, id: string, signal: AbortSignal): Promise<Thread> {
  const read = (query: { after?: number; limit?: number }) => (
    unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/{id}/messages', { params: { path: { orgId, id }, query }, signal }))
  );
  const known = client.getQueryData<Thread>(threadKey(orgId, id));
  if (!known) {
    const { items, lastSequence, hasMore } = await read({});
    return { items, last: lastSequence, hasOlder: hasMore };
  }

  const waiting = known.items.find(isUnderCheck);
  let after = waiting ? waiting.sequence - 1 : known.items.at(-1)?.sequence ?? 0;
  const found: MessageItem[] = [];
  for (;;) {
    const page = await read({ after, limit: LARGEST_STEP });
    found.push(...page.items);
    after = page.items.at(-1)?.sequence ?? after;
    if (!page.hasMore) {
      // Older messages can have been loaded meanwhile, so they are taken from what is known now.
      const now = client.getQueryData<Thread>(threadKey(orgId, id)) ?? known;
      return { ...now, items: merge(now.items, found), last: page.lastSequence };
    }
  }
}

/** The messages of a conversation. They follow the live connection by themselves. */
export function useThread(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const newest = useLive().positions[id]?.last ?? 0;
  const query = useQuery({
    queryKey: threadKey(orgId, id),
    queryFn: ({ signal }) => readThread(client, orgId, id, signal),
    refetchInterval: ({ state }) => (state.data && state.error ? NEXT_TRY_MS : pauseWhileChecked(state.data?.items.flatMap(statesOf))),
  });
  const { data, isFetching, isError, refetch } = query;
  const isBehind = data !== undefined && data.last < newest;
  useEffect(() => {
    if (isBehind && !isFetching && !isError) {
      void refetch();
    }
  }, [isBehind, isFetching, isError, refetch]);
  return query;
}

/** Loads the messages before the first one that is shown. */
export function useOlder(id: string) {
  const orgId = useOrgId();
  const client = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      const before = client.getQueryData<Thread>(threadKey(orgId, id))?.items[0]?.sequence;
      if (before === undefined) {
        return;
      }

      const page = await unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/{id}/messages', { params: { path: { orgId, id }, query: { before } } }));
      client.setQueryData<Thread>(threadKey(orgId, id), (now) => now && { ...now, items: merge(page.items, now.items), hasOlder: page.hasMore });
    },
  });
}

/** Reads what has arrived since the last known message, such as the one that was just sent. */
export const refreshThread = (client: QueryClient, orgId: string, id: string) => client.refetchQueries({ queryKey: threadKey(orgId, id) });

function follow(change: () => void) {
  document.addEventListener('visibilitychange', change);
  return () => document.removeEventListener('visibilitychange', change);
}

const isShown = () => document.visibilityState === 'visible';

/** Tells the server how far the person has read. A window in the background reads nothing. */
export function useMarkSeen(id: string, last: number, read: number) {
  const orgId = useOrgId();
  const client = useQueryClient();
  const isVisible = useSyncExternalStore(follow, isShown);
  const { mutate, error } = useMutation({
    mutationFn: (sequence: number) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/conversations/{id}/read', { params: { path: { orgId, id } }, body: { sequence } }))
    ),
    onSuccess: (_, sequence) => {
      noteRead(client, orgId, id, sequence);
      return refreshConversations(client, orgId);
    },
  });
  const isUnread = last > read;
  useEffect(() => {
    if (isVisible && isUnread) {
      mutate(last);
    }
  }, [isVisible, isUnread, last, mutate]);
  return error;
}

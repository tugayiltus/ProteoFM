import { skipToken, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useEffect, useRef } from 'react';
import { api, unwrap } from '../../api/client';
import { accountKey } from '../../api/queries';
import type { Account } from '../../api/session';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { canUseMessages, conversationKey, messagesRoot, refreshConversations } from './messages';

/** One line of the live connection. It carries numbers only: what a message says is always read with the rights of the reader. */
interface LiveSignal {
  kind: 'Position' | 'Closed' | 'Alive' | 'Ended';
  conversationId?: string | null;
  lastSequence?: number | null;
  readSequence?: number | null;
}

/** The number of the latest message of a conversation, and of the last one that the person has read. */
export interface Position { last: number; read: number }

export interface Live {
  positions: Readonly<Record<string, Position>>;
  /** The conversations in which the person no longer takes part. */
  closed: readonly string[];
  /** Whether the live connection has been missing for a while. */
  isAway: boolean;
  /** Whether the person has left the organization. */
  hasEnded: boolean;
}

const NOTHING: Live = { positions: {}, closed: [], isAway: false, hasEnded: false };

/** A short gap is no news. The browser connects again by itself, and what was missed is read then. */
const GAP_MS = 5000;
const NEXT_TRY_MS = 15_000;
/** Shorter than the time after which the server takes an old sign for no sign. */
const PRESENCE_PAUSE_MS = 30_000;
/** Whoever has not touched anything for so long is taken as gone. */
const ATTENDED_MS = 5 * 60_000;

const liveKey = (orgId: string) => ['live', orgId] as const;

function changeLive(client: QueryClient, orgId: string, change: (live: Live) => Live) {
  client.setQueryData<Live>(liveKey(orgId), (live) => change(live ?? NOTHING));
}

/**
 * Takes conversations that have ended for the person off this screen. Nothing of them stays in memory, also not a text that was never sent.
 * A page calls it too, when an answer of the server says so before the live connection does.
 */
export function endConversations(client: QueryClient, orgId: string, ids: readonly string[]) {
  changeLive(client, orgId, (live) => ({
    ...live,
    positions: Object.fromEntries(Object.entries(live.positions).filter(([id]) => !ids.includes(id))),
    closed: [...new Set([...live.closed, ...ids])],
  }));
  ids.forEach((id) => client.removeQueries({ queryKey: conversationKey(orgId, id) }));
}

/**
 * Keeps one live connection for the whole app while somebody is signed in, and with it everything that several places show the same:
 * how far each conversation is, what is unread, and which conversations have ended. Pages only read it, so there is never a second truth.
 */
export function usePresenceSync(account: Account) {
  const client = useQueryClient();
  const orgId = account.organization.id;
  const isMember = canUseMessages(account);
  useEffect(() => {
    if (!isMember) {
      return undefined;
    }

    let source: EventSource;
    let nextTry: ReturnType<typeof setTimeout> | undefined;
    let notice: ReturnType<typeof setTimeout> | undefined;
    // After each connection the server first names every conversation. Until it has done so, what is known may be old.
    let gathered: Record<string, Position> | null = {};

    const arrive = () => {
      clearTimeout(notice);
      notice = undefined;
      if (gathered) {
        const positions = gathered;
        gathered = null;
        const before = client.getQueryData<Live>(liveKey(orgId))?.positions ?? {};
        endConversations(client, orgId, Object.keys(before).filter((id) => !(id in positions)));
        changeLive(client, orgId, (live) => ({ ...live, positions, closed: live.closed.filter((id) => !(id in positions)) }));
        void refreshConversations(client, orgId);
      }

      changeLive(client, orgId, (live) => (live.isAway ? { ...live, isAway: false } : live));
    };
    const read = ({ kind, conversationId, lastSequence, readSequence }: LiveSignal) => {
      if (kind === 'Alive') {
        arrive();
      } else if (kind === 'Ended') {
        source.close();
        client.removeQueries({ queryKey: messagesRoot(orgId) });
        changeLive(client, orgId, () => ({ ...NOTHING, hasEnded: true }));
        void client.invalidateQueries({ queryKey: accountKey });
      } else if (conversationId && kind === 'Closed') {
        endConversations(client, orgId, [conversationId]);
        void refreshConversations(client, orgId);
      } else if (conversationId) {
        const position = { last: lastSequence ?? 0, read: readSequence ?? 0 };
        if (gathered) {
          gathered[conversationId] = position;
          return;
        }

        changeLive(client, orgId, (live) => ({
          ...live, positions: { ...live.positions, [conversationId]: position }, closed: live.closed.filter((id) => id !== conversationId),
        }));
        void refreshConversations(client, orgId);
      }
    };
    const connect = () => {
      gathered = {};
      source = new EventSource(`/api/v1/orgs/${orgId}/messages/live`);
      source.onmessage = ({ data }: MessageEvent<string>) => read(JSON.parse(data) as LiveSignal);
      source.onerror = () => {
        gathered = {};
        notice ??= setTimeout(() => changeLive(client, orgId, (live) => ({ ...live, isAway: true })), GAP_MS);
        if (source.readyState === EventSource.CLOSED) {
          // The server has refused, and the browser does not try again. The account tells whether the person is still signed in.
          void client.invalidateQueries({ queryKey: accountKey });
          clearTimeout(nextTry);
          nextTry = setTimeout(connect, NEXT_TRY_MS);
        }
      };
    };
    // A page that the browser puts aside gives its connection back, and takes a new one when the person returns to it.
    const leave = () => source.close();
    const comeBack = ({ persisted }: PageTransitionEvent) => {
      if (persisted) {
        connect();
      }
    };
    connect();
    window.addEventListener('pagehide', leave);
    window.addEventListener('pageshow', comeBack);
    return () => {
      window.removeEventListener('pagehide', leave);
      window.removeEventListener('pageshow', comeBack);
      source.close();
      clearTimeout(nextTry);
      clearTimeout(notice);
      client.removeQueries({ queryKey: liveKey(orgId) });
    };
  }, [client, orgId, isMember]);
}

function useLiveOf(orgId: string) {
  const { data = NOTHING } = useQuery<Live>({ queryKey: liveKey(orgId), queryFn: skipToken, gcTime: Infinity });
  return data;
}

/** What the live connection has told so far. */
export const useLive = () => useLiveOf(useOrgId());

/** How many messages nobody has looked at yet, in all conversations of the person. */
export function useUnread(account: Account) {
  const { positions } = useLiveOf(account.organization.id);
  return Object.values(positions).reduce((sum, { last, read }) => sum + Math.max(0, last - read), 0);
}

/** Notes at once what the person has just read here. The live connection confirms it a moment later. */
export function noteRead(client: QueryClient, orgId: string, id: string, read: number) {
  changeLive(client, orgId, (live) => {
    const position = live.positions[id];
    return position && position.read < read ? { ...live, positions: { ...live.positions, [id]: { ...position, read } } } : live;
  });
}

const ACTS = ['pointermove', 'pointerdown', 'keydown', 'scroll'] as const;

/**
 * Calls again and again while somebody is at the screen, and at once when they come back to it. Each call to the server keeps the session alive,
 * so an abandoned screen asks nothing and the session ends in its time.
 */
function useWhileAttended(call: () => void, isWanted: boolean) {
  const latest = useRef(call);
  useEffect(() => {
    latest.current = call;
  });
  useEffect(() => {
    if (!isWanted) {
      return undefined;
    }

    let acted = Date.now();
    let called = Date.now();
    const callAgain = () => {
      const now = Date.now();
      if (now - called >= PRESENCE_PAUSE_MS && now - acted < ATTENDED_MS && document.visibilityState === 'visible') {
        called = now;
        latest.current();
      }
    };
    const act = () => {
      acted = Date.now();
      callAgain();
    };
    const clock = setInterval(callAgain, PRESENCE_PAUSE_MS);
    ACTS.forEach((name) => window.addEventListener(name, act, { passive: true }));
    return () => {
      clearInterval(clock);
      ACTS.forEach((name) => window.removeEventListener(name, act));
    };
  }, [isWanted]);
}

/** Who takes part in a conversation. Whether somebody is connected and whether they are on duty are two different facts. */
export function usePresence(id: string, page: number, isWanted = true) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  const people = useQuery({
    queryKey: [...conversationKey(orgId, id), 'people', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/conversations/{id}/people', { params: { path: { orgId, id }, query }, signal })),
    enabled: isWanted,
  });
  useWhileAttended(() => void people.refetch(), isWanted);
  return people;
}

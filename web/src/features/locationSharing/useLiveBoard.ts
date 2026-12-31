import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { api, ApiError, unwrap } from '../../api/client';
import { accountKey, isPassing } from '../../api/queries';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];
export type LiveBoard = Schemas['LiveBoard'];
export type LivePerson = Schemas['LivePerson'];

interface Shown {
  board: LiveBoard | null;
  /** When this browser received the board. */
  readAt: number;
  /** Why no board is shown. A connection that is only away comes back by itself. */
  loss: 'Away' | 'Ended' | null;
  error: unknown;
}

const NOTHING: Shown = { board: null, readAt: 0, loss: null, error: null };

const NEXT_TRY_MS = 15_000;
/** The server gives a sign about every 20 seconds. Whoever misses two of them cannot know any more whether the board is true. */
const LONGEST_SILENCE_MS = 45_000;

/**
 * The live board of one site. The stream says only that something has changed, and the board is read again then. Positions live in the state
 * of the page that shows them and never in the cache of the queries: they are gone with the connection, the right, or the page.
 */
export function useLiveBoard(facilityId: string) {
  const client = useQueryClient();
  const orgId = useOrgId();
  const [attempt, setAttempt] = useState(0);
  const [shown, setShown] = useState(NOTHING);
  useEffect(() => {
    let source: EventSource;
    let nextTry: ReturnType<typeof setTimeout> | undefined;
    let silence: ReturnType<typeof setTimeout> | undefined;
    let reading: AbortController | null = null;
    let isStale = false;

    const drop = (loss: Shown['loss'], error: unknown = null) => {
      reading?.abort();
      reading = null;
      setShown({ ...NOTHING, loss, error });
    };

    const close = () => {
      clearTimeout(nextTry);
      clearTimeout(silence);
      reading?.abort();
      source.close();
    };

    const end = (error: unknown = null) => {
      close();
      drop('Ended', error);
      // A right or the whole session is gone. The menu must not offer the page any longer.
      void client.invalidateQueries({ queryKey: accountKey });
    };

    const tryLater = () => {
      close();
      drop('Away');
      nextTry = setTimeout(connect, NEXT_TRY_MS);
    };

    const read = async () => {
      if (reading) {
        // One more look follows this one, however many changes come in between.
        isStale = true;
        return;
      }

      const own = new AbortController();
      const { signal } = own;
      reading = own;
      isStale = false;
      try {
        const board = await unwrap(api.GET('/api/v1/orgs/{orgId}/dispatch/live', { params: { path: { orgId }, query: { facilityId } }, signal }));
        if (signal.aborted) {
          return;
        }

        reading = null;
        setShown({ board, readAt: Date.now(), loss: null, error: null });
        if (isStale) {
          void read();
        }
      } catch (error) {
        if (signal.aborted) {
          return;
        }

        if (isPassing(error) || !(error instanceof ApiError)) {
          tryLater();
        } else {
          end(error);
        }
      }
    };

    const listen = () => {
      clearTimeout(silence);
      silence = setTimeout(tryLater, LONGEST_SILENCE_MS);
    };

    function connect() {
      source = new EventSource(`/api/v1/orgs/${orgId}/dispatch/live/stream?facilityId=${encodeURIComponent(facilityId)}`);
      listen();
      source.onmessage = ({ data }: MessageEvent<string>) => {
        const { kind } = JSON.parse(data) as Schemas['SharingSignal'];
        if (kind === 'Ended') {
          end();
          return;
        }

        listen();
        if (kind === 'Changed') {
          void read();
        }
      };
      source.onerror = () => {
        if (source.readyState === EventSource.CLOSED) {
          // The server has refused. The browser does not say why, but the account does.
          tryLater();
          void client.invalidateQueries({ queryKey: accountKey });
        } else {
          // The browser connects again by itself. The first sign after that is a change.
          drop('Away');
        }
      };
    }

    connect();
    return close;
  }, [client, orgId, facilityId, attempt]);

  const retry = () => {
    setShown(NOTHING);
    setAttempt((count) => count + 1);
  };
  return { ...shown, retry };
}

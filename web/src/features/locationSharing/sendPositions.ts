import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { problemOf, type PositionProblem } from '../fieldRules/position';

/**
 * The first position waits a moment after a start or a break. The server refuses one that was measured before it, and the clocks of the
 * device and the server are never quite the same.
 */
const FIRST_WAIT_MS = 5000;
/** So long may the device look for one position. */
const LONGEST_SEARCH_MS = 30_000;
const TOO_MANY_REQUESTS = 429;

/** A position that was lost on its way. The next one has its own chance. */
const isLost = (error: unknown) => isPassing(error) || (error instanceof ApiError && error.status === TOO_MANY_REQUESTS);

export interface Sending {
  orgId: string;
  samplingSeconds: number;
  /** One position has arrived. */
  onArrived: () => void;
  /** One position did not arrive. It is not kept. */
  onLost: () => void;
  /** The device gives no position. */
  onProblem: (problem: PositionProblem) => void;
  /** The server wants no more positions. */
  onRefused: (error: unknown) => void;
}

/**
 * Measures and sends one position after another until the returned function is called. Between two of them the device does not look for
 * itself. A position lives only until its request has ended: it is not stored, not repeated and not told to anybody else.
 */
export function sendPositions({ orgId, samplingSeconds, onArrived, onLost, onProblem, onRefused }: Sending): () => void {
  const requests = new AbortController();
  const { signal } = requests;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let watch: number | null = null;

  const unwatch = () => {
    if (watch !== null) {
      navigator.geolocation.clearWatch(watch);
      watch = null;
    }
  };

  const end = () => {
    clearTimeout(timer);
    unwatch();
    requests.abort();
  };

  const send = async ({ coords: { latitude, longitude, accuracy }, timestamp }: GeolocationPosition) => {
    try {
      await unwrap(api.POST('/api/v1/orgs/{orgId}/profile/location-sharing/points', {
        params: { path: { orgId } },
        body: { latitude, longitude, accuracyMeters: accuracy, measuredAt: new Date(timestamp).toISOString() },
        signal,
      }));
      if (!signal.aborted) {
        onArrived();
      }
    } catch (error) {
      if (signal.aborted) {
        return;
      }

      if (isLost(error)) {
        onLost();
      } else {
        end();
        onRefused(error);
      }
    }
  };

  const measure = () => {
    const wait = () => {
      unwatch();
      timer = setTimeout(measure, samplingSeconds * 1000);
    };
    watch = navigator.geolocation.watchPosition(
      (position) => {
        wait();
        void send(position);
      },
      ({ code }) => {
        const problem = problemOf(code);
        if (problem === 'denied') {
          end();
        } else {
          wait();
        }

        onProblem(problem);
      },
      { enableHighAccuracy: true, timeout: LONGEST_SEARCH_MS, maximumAge: 0 },
    );
  };

  timer = setTimeout(measure, FIRST_WAIT_MS);
  return end;
}

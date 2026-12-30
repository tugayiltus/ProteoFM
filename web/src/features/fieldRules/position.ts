import type { components } from '../../api/schema';

export type Position = components['schemas']['Position'];

/** Why the device gave no position. */
export type PositionProblem = 'unsupported' | 'denied' | 'timeout' | 'unavailable';

export class PositionError extends Error {
  constructor(readonly reason: PositionProblem) {
    super(reason);
    this.name = 'PositionError';
  }
}

const PERMISSION_DENIED = 1;
const TIMEOUT = 3;
/** So long may the device look for a better answer. */
const LONGEST_WAIT_MS = 30_000;

const REASONS: Partial<Record<number, PositionProblem>> = { [PERMISSION_DENIED]: 'denied', [TIMEOUT]: 'timeout' };

/** What the number means that a browser gives with a refusal. */
export const problemOf = (code: number): PositionProblem => REASONS[code] ?? 'unavailable';

/**
 * Measures once, at the moment when the person presses a button. The browser asks for its permission then, and never before.
 * A position that the device still remembers is not taken.
 */
export function measurePosition(): Promise<Position> {
  return new Promise((resolve, reject) => {
    if (!('geolocation' in navigator)) {
      reject(new PositionError('unsupported'));
      return;
    }

    navigator.geolocation.getCurrentPosition(
      ({ coords: { latitude, longitude, accuracy }, timestamp }) => resolve({
        latitude, longitude, accuracyMeters: accuracy, measuredAt: new Date(timestamp).toISOString(),
      }),
      ({ code }) => reject(new PositionError(problemOf(code))),
      { enableHighAccuracy: true, timeout: LONGEST_WAIT_MS, maximumAge: 0 },
    );
  });
}

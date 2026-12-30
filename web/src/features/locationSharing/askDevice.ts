import { PositionError, problemOf } from '../fieldRules/position';

/** So long may the device take. The person can already have answered, and only the position is missing. */
const LONGEST_WAIT_MS = 10_000;

/**
 * Lets the browser ask for its permission, at the moment when the person presses a button. The position is not used. A device that does not
 * find itself now can do so later, so only a refusal and a device without this ability end the step.
 */
export function askDevice(): Promise<void> {
  return new Promise((resolve, reject) => {
    if (!('geolocation' in navigator)) {
      reject(new PositionError('unsupported'));
      return;
    }

    navigator.geolocation.getCurrentPosition(
      () => resolve(),
      ({ code }) => {
        const problem = problemOf(code);
        if (problem === 'denied') {
          reject(new PositionError(problem));
        } else {
          resolve();
        }
      },
      { enableHighAccuracy: false, timeout: LONGEST_WAIT_MS, maximumAge: Infinity },
    );
  });
}

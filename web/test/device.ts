import { act, cleanup } from '@testing-library/react';

interface Watch { tell: PositionCallback; refuse: PositionErrorCallback }

export const REFUSED = 1;
export const NOT_FOUND = 2;

/** Coordinates that no page may show, store or write anywhere by accident. */
export const FIX = { latitude: 41.0123, longitude: 29.0456, accuracy: 12 };

/** Stands for the device that knows where it is. It says only what the test lets it say. */
export class FakeDevice {
  /** How often a page asked for the position once. That is the moment when a browser asks for its permission. */
  asked = 0;
  /** The number of the refusal that the next question gets. */
  refusal: number | null = null;
  readonly watches = new Map<number, Watch>();
  #last = 0;

  getCurrentPosition = (tell: PositionCallback, refuse?: PositionErrorCallback | null) => {
    this.asked += 1;
    if (this.refusal === null) {
      tell(fixOf());
    } else {
      refuse?.(errorOf(this.refusal));
    }
  };

  watchPosition = (tell: PositionCallback, refuse?: PositionErrorCallback | null) => {
    this.#last += 1;
    this.watches.set(this.#last, { tell, refuse: refuse ?? (() => undefined) });
    return this.#last;
  };

  clearWatch = (id: number) => {
    this.watches.delete(id);
  };

  /** Finds itself, for every page that watches. */
  find = () => act(() => [...this.watches.values()].forEach(({ tell }) => tell(fixOf())));

  fail = (code: number) => act(() => [...this.watches.values()].forEach(({ refuse }) => refuse(errorOf(code))));
}

function fixOf(): GeolocationPosition {
  const coords = { ...FIX, altitude: null, altitudeAccuracy: null, heading: null, speed: null };
  return { coords: { ...coords, toJSON: () => coords }, timestamp: Date.now(), toJSON: () => coords };
}

const errorOf = (code: number): GeolocationPositionError => ({ code, message: '', PERMISSION_DENIED: 1, POSITION_UNAVAILABLE: 2, TIMEOUT: 3 });

export function carryDevice(): FakeDevice {
  const device = new FakeDevice();
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: device });
  return device;
}

/** The page goes first, because it gives its watch back to the device. */
export function leaveDevice() {
  cleanup();
  Reflect.deleteProperty(navigator, 'geolocation');
}

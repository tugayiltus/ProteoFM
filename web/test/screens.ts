import { vi } from 'vitest';

/** A screen on which only these media queries hold. The list of jsdom keeps its functions in its class, so a copy of it would have none. */
export function screenWith(...queries: string[]) {
  vi.spyOn(window, 'matchMedia').mockImplementation((media) => ({
    matches: queries.includes(media), media, onchange: null, dispatchEvent: () => false,
    addListener: () => undefined, removeListener: () => undefined,
    addEventListener: () => undefined, removeEventListener: () => undefined,
  }));
}

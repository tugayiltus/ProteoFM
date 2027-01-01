import { vi } from 'vitest';

const ROOT_FONT_SIZE = 16;
const WIDTH = /\((min|max)-width: ([\d.]+)(px|rem)\)/;

/** A screen on which only these media queries hold. The list of jsdom keeps its functions in its class, so a copy of it would have none. */
export const screenWith = (...queries: string[]) => screenWhere((media) => queries.includes(media));

/** A screen that is so many pixels wide. The screen of jsdom has 1024 pixels. */
export const screenOf = (pixels: number) => screenWhere((media) => media.split(', ').some((part) => part.split(' and ').every((condition) => {
  const [, side, length, unit] = WIDTH.exec(condition) ?? [];
  const limit = Number(length) * (unit === 'rem' ? ROOT_FONT_SIZE : 1);
  return side === 'min' ? pixels >= limit : pixels <= limit;
})));

function screenWhere(isTrue: (media: string) => boolean) {
  vi.spyOn(window, 'matchMedia').mockImplementation((media) => ({
    matches: isTrue(media), media, onchange: null, dispatchEvent: () => false,
    addListener: () => undefined, removeListener: () => undefined,
    addEventListener: () => undefined, removeEventListener: () => undefined,
  }));
}

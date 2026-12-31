import { cleanup } from '@testing-library/react';
import { vi } from 'vitest';

const LAST_FRAMES_MS = 1000;

/**
 * Gives the real clock back after a test whose whole page ran on a false one.
 * jsdom draws with one timer. A frame that still waits on the false clock would never come, and jsdom would draw nothing
 * in the tests after it either. So the page goes first, and its last frames are drawn.
 */
export function leaveFalseClock() {
  cleanup();
  vi.advanceTimersByTime(LAST_FRAMES_MS);
  vi.useRealTimers();
}

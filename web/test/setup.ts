import '@testing-library/jest-dom/vitest';

import { cleanup, configure } from '@testing-library/react';
import { afterEach, vi } from 'vitest';
import { FakeEventSource } from './live';

// The first render of a page loads its code. On a busy computer that takes longer than the usual second.
const PATIENCE_MS = 5_000;
configure({ asyncUtilTimeout: PATIENCE_MS });

const inBrowser = typeof window !== 'undefined';

/** Adds a browser function only where jsdom leaves it out. */
function provide(target: object, name: string, value: unknown) {
  if (!(name in target)) {
    Object.defineProperty(target, name, { configurable: true, writable: true, value });
  }
}

// jsdom has no layout and leaves out these functions, which the components call while they mount.
if (inBrowser) {
  provide(window, 'matchMedia', (query: string) => ({
    matches: false, media: query, onchange: null, dispatchEvent: () => false,
    addListener: () => undefined, removeListener: () => undefined,
    addEventListener: () => undefined, removeEventListener: () => undefined,
  }));
  provide(window, 'ResizeObserver', class {
    observe = vi.fn();
    unobserve = vi.fn();
    disconnect = vi.fn();
  });
  provide(window, 'EventSource', FakeEventSource);
  provide(Element.prototype, 'scrollIntoView', () => undefined);
  provide(HTMLDialogElement.prototype, 'showModal', function showModal(this: HTMLDialogElement) {
    this.open = true;
  });
  provide(HTMLDialogElement.prototype, 'close', function close(this: HTMLDialogElement) {
    this.open = false;
    this.dispatchEvent(new Event('close'));
  });
  provide(HTMLElement.prototype, 'showPopover', () => undefined);
  provide(HTMLElement.prototype, 'hidePopover', () => undefined);
}

afterEach(async () => {
  if (inBrowser) {
    cleanup();
    FakeEventSource.instances = [];
    window.localStorage.clear();
    window.sessionStorage.clear();
    // Astryx announces in regions that it keeps for the life of the page, so also for the next test.
    // It writes the words one frame later: wait for that frame, or they appear after the regions are emptied.
    await new Promise((resolve) => { window.requestAnimationFrame(resolve); });
    document.querySelectorAll('[data-astryx-live-region]').forEach((region) => { region.textContent = ''; });
  }
});

import { act } from '@testing-library/react';

/** Puts the page behind another tab, or brings it back. */
export const showPage = (isVisible: boolean) => act(() => {
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: isVisible ? 'visible' : 'hidden' });
  document.dispatchEvent(new Event('visibilitychange'));
});

export const forgetVisibility = () => Reflect.deleteProperty(document, 'visibilityState');

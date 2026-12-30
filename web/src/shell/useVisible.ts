import { useSyncExternalStore } from 'react';

const subscribe = (tell: () => void) => {
  document.addEventListener('visibilitychange', tell);
  return () => document.removeEventListener('visibilitychange', tell);
};

/** Whether somebody can see the page. It is not so in another tab, under a locked screen or in a closed window. */
export const useVisible = () => useSyncExternalStore(subscribe, () => document.visibilityState === 'visible');

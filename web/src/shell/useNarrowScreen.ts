import { useMediaQuery } from '@astryxdesign/core/hooks';

/** Up to here filters would fill the first screen, and a table would show one column. */
const NARROW_SCREEN = '(max-width: 40rem)';

export const useNarrowScreen = () => useMediaQuery(NARROW_SCREEN);

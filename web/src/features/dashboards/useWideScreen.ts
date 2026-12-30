import { useMediaQuery } from '@astryxdesign/core/hooks';

/** From here on four cards fit beside each other. Below that each card takes the width that there is. */
const WIDE_SCREEN = '(min-width: 64rem)';

export const useWideScreen = () => useMediaQuery(WIDE_SCREEN);

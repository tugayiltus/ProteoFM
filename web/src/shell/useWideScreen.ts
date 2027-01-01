import { useMediaQuery } from '@astryxdesign/core/hooks';

/** From here on two columns, or four cards, fit beside the menu. Below that everything stands in one column. */
const WIDE_SCREEN = '(min-width: 64rem)';

export const useWideScreen = () => useMediaQuery(WIDE_SCREEN);

/** A form keeps texts, so several chosen ids stand in one text. */
const BETWEEN = ',';

export const joined = (ids: readonly (string | number)[]) => ids.join(BETWEEN);
export const parted = (text: string) => (text ? text.split(BETWEEN) : []);

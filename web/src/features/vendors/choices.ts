/** A form keeps text only, so several choices stand in one value. An id holds no comma. */
const SEPARATOR = ',';
export const joined = (ids: readonly string[]) => ids.join(SEPARATOR);
export const listOf = (value: string | undefined) => (value ? value.split(SEPARATOR) : []);

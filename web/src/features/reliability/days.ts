import type { useAddressFilter } from '../../shell/useAddressFilter';
import { periodOf } from '../reports/period';

/** The first and the last day in the address. These questions know no "today". */
export const daysOf = (address: ReturnType<typeof useAddressFilter>) => periodOf((name) => (name === 'today' ? null : address.text(name)));

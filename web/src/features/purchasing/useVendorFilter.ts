import { useState } from 'react';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import type { Entry } from '../assets/assets';
import { useUnreadLabel } from '../insights/useUnreadLabel';
import { useVendor } from '../vendors/vendors';

/** The vendor that stands in the address of a list. After a reload only its id is known, so its name is read again. */
export function useVendorFilter(address: ReturnType<typeof useAddressFilter>) {
  const unread = useUnreadLabel();
  const [chosen, setChosen] = useState<Entry | null>(null);
  const id = address.id('vendor');
  const isKnown = chosen?.id === id;
  const { data, error } = useVendor(isKnown ? null : id);
  const read = (): Entry | null => (id === null ? null : { id, label: data?.name ?? unread(error) });
  return {
    value: isKnown ? chosen : read(),
    onChange: (next: Entry | null) => {
      setChosen(next);
      address.change('vendor', next?.id ?? null);
    },
  };
}

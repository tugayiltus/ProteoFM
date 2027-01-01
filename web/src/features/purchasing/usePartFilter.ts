import { useState } from 'react';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useUnreadLabel } from '../insights/useUnreadLabel';
import { partEntry, usePart, type PartEntry } from '../parts/parts';

/** The part that stands in the address of a list. After a reload only its id is known, so its name is read again. */
export function usePartFilter(address: ReturnType<typeof useAddressFilter>) {
  const unread = useUnreadLabel();
  const [chosen, setChosen] = useState<PartEntry | null>(null);
  const id = address.id('part');
  const isKnown = chosen?.id === id;
  const { data, error } = usePart(isKnown ? null : id);
  // The filter shows no quantity, so the unit does not matter while the part is not there.
  const read = (): PartEntry | null => {
    if (data) {
      return partEntry(data.part);
    }

    return id === null ? null : { id, label: unread(error), unit: 'Piece' };
  };
  return {
    value: isKnown ? chosen : read(),
    onChange: (next: PartEntry | null) => {
      setChosen(next);
      address.change('part', next?.id ?? null);
    },
  };
}

import { useSearchParams } from 'react-router';

export const PAGE_SIZE = 25;

export type StateFilter = 'active' | 'inactive' | null;

/** The filter of a list stands in the address, so that a person can share or reload what they see. */
export function useAddressFilter() {
  const [address, setAddress] = useSearchParams();
  const text = address.get('state');
  const state: StateFilter = text === 'active' || text === 'inactive' ? text : null;
  const page = Number(address.get('page'));
  /** Changes several filters in one step. Two steps after each other would lose the first one. */
  const changeAll = (values: Record<string, string | null>) => void setAddress((current) => {
    const next = new URLSearchParams(current);
    // Another filter gives other pages, so the person starts again at the first one.
    next.delete('page');
    for (const [name, value] of Object.entries(values)) {
      next.delete(name);
      if (value) {
        next.append(name, value);
      }
    }

    return next;
  }, { replace: true });
  return {
    search: address.get('search') ?? '',
    state,
    page: Number.isInteger(page) && page > 0 ? page : 1,
    text: (name: string) => address.get(name),
    change: (name: string, value: string | null) => changeAll({ [name]: value }),
    changeAll,
  };
}

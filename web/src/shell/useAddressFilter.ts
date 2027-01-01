import { useLocation, useSearchParams } from 'react-router';

export const PAGE_SIZE = 25;
/** The server refuses a higher number. */
const LAST_PAGE = 21_474_836;
const ID = /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i;

/** What the address keeps besides the filters: the place in the list and the form in which it is shown. */
const NO_FILTERS: readonly string[] = ['page', 'search', 'tab', 'view', 'viewPage', 'saved', 'week'];

export type StateFilter = 'active' | 'inactive' | null;

/** The address of another page that knows the filter for the site. */
export const inSite = (path: string, site: string | null) => (site ? `${path}?${new URLSearchParams({ site })}` : path);

/** The filter of a list stands in the address, so that a person can share or reload what they see. */
export function useAddressFilter() {
  const { pathname } = useLocation();
  const [address, setAddress] = useSearchParams();
  const withFilters = (current: URLSearchParams, values: Record<string, string | null>) => {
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
  };
  const text = address.get('state');
  const state: StateFilter = text === 'active' || text === 'inactive' ? text : null;
  const page = Number(address.get('page'));
  /** Changes several filters in one step. Two steps after each other would lose the first one. */
  const changeAll = (values: Record<string, string | null>) => void setAddress(
    (current) => withFilters(current, values), { replace: true },
  );
  /**
   * Changes a filter before the next frame. A field that searches gives the focus to the chosen entry in that frame, and the
   * usual change of the address can come later. Then nothing is there yet that could take the focus.
   */
  const choose = (name: string, value: string | null) => void setAddress(
    (current) => withFilters(current, { [name]: value }), { replace: true, flushSync: true },
  );
  return {
    /** How many filters are set. The search is not one of them, because its field is always in view. */
    filterCount: [...address].filter(([name, value]) => value !== '' && !NO_FILTERS.includes(name)).length,
    search: address.get('search') ?? '',
    state,
    page: Number.isInteger(page) && page > 0 ? Math.min(page, LAST_PAGE) : 1,
    text: (name: string) => address.get(name),
    /** The id of a record. The server would refuse anything else, so an invented one is left out. */
    id: (name: string) => {
      const id = address.get(name);
      return id && ID.test(id) ? id : null;
    },
    change: (name: string, value: string | null) => changeAll({ [name]: value }),
    changeAll,
    choose,
    /** The address of the same list with another filter, for a link. */
    linkWith: (values: Record<string, string | null>) => `${pathname}?${withFilters(address, values)}`,
    /** The address of another page that carries the filters and the page of the list along, so that a link back finds them. */
    carryTo: (path: string, values: Record<string, string | null>) => `${path}?${withFilters(address, { page: address.get('page'), ...values })}`,
  };
}

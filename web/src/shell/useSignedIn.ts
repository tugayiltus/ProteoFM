import { useOutletContext } from 'react-router';
import type { Account } from '../api/session';

/** The person whose page is open. Only for pages below SignedIn. */
export const useSignedIn = () => useOutletContext<Account>();

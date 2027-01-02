import { isAllowedIn, type Permission } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';

/** The sites in which the person has one of these rights. */
export function useSitesWith(rights: readonly Permission[]) {
  const account = useSignedIn();
  const { data: tree, error } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && rights.some((right) => isAllowedIn(account, right, id)));
  return { sites, error };
}

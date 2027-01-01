import { useDates } from '../../shell/useDates';
import { useLocationTree } from '../locations/locations';

/** The time zone of a site, in which its work is planned. Until the site is known it is the one of the person. */
export function useSiteZone(facilityId: string) {
  const { timeZone } = useDates();
  const { data: tree } = useLocationTree();
  return tree?.find(({ id }) => id === facilityId)?.timeZone ?? timeZone;
}

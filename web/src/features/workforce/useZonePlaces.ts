import { useTranslation } from 'react-i18next';
import { sampleName } from '../../shell/samples';
import { placesIn, useLocationTree, wayTo } from '../locations/locations';
import { usePlannedSites, type ServiceZoneItem, type ZonePlace } from './workforce';

/** One id for a place of a zone. The id of a site stands for the whole site. */
export const placeId = ({ facilityId, locationId }: ZonePlace) => locationId ?? facilityId;

/** The names of the places of zones, and what can be chosen for one. */
export function useZonePlaces() {
  const { t } = useTranslation();
  const { data: tree, error } = useLocationTree();
  const { sites } = usePlannedSites();
  const byId = new Map((tree ?? []).map((item) => [item.id, item]));
  const nameOf = (id: string) => {
    const item = byId.get(id);
    if (!item) {
      return null;
    }

    const way = wayTo(byId, item).map((one) => sampleName(t, one)).join(' › ');
    return item.kind === 'Facility' ? t('workforce.wholeSite', { site: way }) : way;
  };
  return {
    error,
    nameOf,
    /** A zone counts in all of its sites, so only who plans the work of all of them changes it. */
    canChange: ({ places }: ServiceZoneItem) => places.every(({ facilityId }) => sites?.some(({ id }) => id === facilityId)),
    /** Every site as a whole, the places of the given site, and those that are chosen already. */
    optionsFor: (site: string, chosen: readonly string[]) => {
      const offered = [
        ...(sites ?? []).map(({ id }) => ({ value: id, label: nameOf(id) ?? id })),
        ...placesIn(t, tree ?? [], site, null),
      ];
      const known = new Set(offered.map(({ value }) => value));
      return [...offered, ...chosen.filter((id) => !known.has(id)).map((id) => ({ value: id, label: nameOf(id) ?? id }))];
    },
    placeOf: (id: string): ZonePlace => {
      const item = byId.get(id);
      return item && item.kind !== 'Facility' ? { facilityId: item.facilityId, locationId: id } : { facilityId: id, locationId: null };
    },
  };
}

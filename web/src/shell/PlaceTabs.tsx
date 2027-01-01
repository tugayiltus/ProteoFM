import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useLocation } from 'react-router';

export interface Place {
  address: string;
  label: string;
}

/** The ways between the pages of one area. Each page has its own address, so these are links. One page alone needs no way. */
export function PlaceTabs({ label, places }: { label: string; places: readonly Place[] }) {
  const { pathname } = useLocation();
  if (places.length < 2) return null;
  return (
    <TabList aria-label={label} value={pathname} onChange={() => undefined} hasDivider>
      {places.map((place) => <Tab key={place.address} value={place.address} label={place.label} href={place.address} />)}
    </TabList>
  );
}

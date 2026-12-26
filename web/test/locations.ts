import type { components } from '../src/api/schema';

export type LocationItem = components['schemas']['LocationItem'];
type LocationDetails = components['schemas']['LocationDetails'];

const id = (last: number) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const SITE: LocationItem = {
  id: id(71), facilityId: id(71), parentId: null, kind: 'Facility', code: 'MAIN', name: 'Main site', timeZone: 'Europe/Istanbul', isActive: true, isSample: false, version: 1,
};
export const BUILDING: LocationItem = { ...SITE, id: id(72), parentId: SITE.id, kind: 'Building', code: 'B1', name: 'Laboratory', timeZone: null };
export const FLOOR: LocationItem = { ...BUILDING, id: id(73), parentId: BUILDING.id, kind: 'Floor', code: 'B1-2', name: 'Second floor' };
export const ROOM: LocationItem = { ...BUILDING, id: id(74), parentId: FLOOR.id, kind: 'Area', code: 'R204', name: 'Cold room', isActive: false };
export const OTHER_SITE: LocationItem = { ...SITE, id: id(75), facilityId: id(75), code: 'WEST', name: 'West site' };
export const TREE = [SITE, BUILDING, FLOOR, ROOM, OTHER_SITE];

export const LOCATION_HISTORY: components['schemas']['LocationHistoryItem'][] = [
  { id: id(81), action: 'location.label_created', actorName: 'Ada Yılmaz', occurredAt: '2026-12-24T09:00:00Z' },
  { id: id(82), action: 'location.updated', actorName: 'Bora Kaya', occurredAt: '2026-12-23T09:00:00Z' },
  { id: id(83), action: 'location.created', actorName: null, occurredAt: '2026-12-22T09:00:00Z' },
];

/** A location as its own page reads it, with the way from the site down. */
export function details(item: LocationItem): LocationDetails {
  const parent = TREE.find((other) => other.id === item.parentId);
  return { ...item, path: [...(parent ? details(parent).path : []), { id: item.id, name: item.name }] };
}

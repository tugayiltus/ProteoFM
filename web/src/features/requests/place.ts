import { placeName, type Entry } from '../assets/assets';
import type { RequestAsset, RequestLocation } from './requests';

export type Place = Entry & { facilityId: string };

/** What a person has already said when the request goes on with a form or without one. */
export interface Draft { asset: RequestAsset | null; place: Place | null; title: string; description: string }

/** The place that a scanned label names. */
export const placeOf = ({ locationId, facilityId, path }: RequestAsset): Place => (
  { id: locationId ?? facilityId, facilityId, label: placeName(path) }
);

export const placeEntry = ({ id, facilityId, path }: RequestLocation): Place => ({ id, facilityId, label: placeName(path) });

/** The part of the body that says where it is. The place of an asset is known to the server. */
export const whereOf = (asset: RequestAsset | null, place: Place | null) => ({
  facilityId: place?.facilityId ?? '',
  locationId: asset || place?.id === place?.facilityId ? null : place?.id ?? null,
  assetId: asset?.id ?? null,
});

import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { assetRoot, useOrgId } from '../assets/assets';
import { locationRoot } from '../locations/locations';

const CODE = /^[2-9A-HJ-NP-Z]{10}$/;
const ADDRESS = /\/q\/([^/?#]+)\/?(?:[?#].*)?$/;
const GROUP_LENGTH = 5;

export const SCAN_ADDRESS = '/scan';
export const resolveAddress = (code: string) => `/q/${code}`;

/** In two groups, as it is printed. */
export const writeLabelCode = (code: string) => `${code.slice(0, GROUP_LENGTH)} ${code.slice(GROUP_LENGTH)}`;

/** The code in a typed or scanned text. The address around it is never opened, so a foreign QR code leads nowhere. */
export function readLabelCode(text: string): string | null {
  const code = (ADDRESS.exec(text.trim())?.[1] ?? text).replace(/[\s-]/g, '').toUpperCase();
  return CODE.test(code) ? code : null;
}

/** What a label is attached to. */
export interface LabelledRecord {
  kind: 'asset' | 'location';
  id: string;
  name: string;
  facilityId: string;
  isSample: boolean;
  address: string;
  /** An inactive location keeps its label, but gets no new one. */
  takesNewLabel: boolean;
}

type Target = Pick<LabelledRecord, 'kind' | 'id'>;

const labelKey = (orgId: string, { kind, id }: Target) => [...(kind === 'asset' ? assetRoot(orgId) : locationRoot(orgId)), 'label', id];

/** The valid label of an asset or a location, or null when it has none. */
export function useLabel(target: Target) {
  const orgId = useOrgId();
  const params = { path: { orgId, id: target.id } };
  return useQuery({
    queryKey: labelKey(orgId, target),
    queryFn: async () => (await unwrap(target.kind === 'asset'
      ? api.GET('/api/v1/orgs/{orgId}/assets/{id}/labels/current', { params })
      : api.GET('/api/v1/orgs/{orgId}/locations/{id}/labels/current', { params }))) ?? null,
  });
}

/** The drawing of a label as the source of an image, where nothing in it can run. */
export function useLabelDrawing(target: Target, labelId: string) {
  const orgId = useOrgId();
  const params = { path: { orgId, id: target.id } };
  return useQuery({
    queryKey: [...labelKey(orgId, target), labelId],
    queryFn: async () => {
      const drawing = await unwrap(target.kind === 'asset'
        ? api.GET('/api/v1/orgs/{orgId}/assets/{id}/labels/current/svg', { params, parseAs: 'text' })
        : api.GET('/api/v1/orgs/{orgId}/locations/{id}/labels/current/svg', { params, parseAs: 'text' }));
      return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
    },
  });
}

/** Makes a label. The one before it, if there is one, stops working. */
export function useCreateLabel({ kind, id }: Target) {
  const orgId = useOrgId();
  const params = { path: { orgId, id } };
  return () => unwrap(kind === 'asset'
    ? api.POST('/api/v1/orgs/{orgId}/assets/{id}/labels', { params })
    : api.POST('/api/v1/orgs/{orgId}/locations/{id}/labels', { params }));
}

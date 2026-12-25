import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { assetRoot, useOrgId } from '../assets/assets';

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

/** The valid label of an asset, or null when it has none. */
export function useLabel(assetId: string) {
  const orgId = useOrgId();
  const params = { path: { orgId, id: assetId } };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'label', assetId],
    queryFn: async () => (await unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/labels/current', { params }))) ?? null,
  });
}

/** The drawing of a label as the source of an image, where nothing in it can run. */
export function useLabelDrawing(assetId: string, labelId: string) {
  const orgId = useOrgId();
  const params = { path: { orgId, id: assetId } };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'label', assetId, labelId],
    queryFn: async () => {
      const drawing = await unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/labels/current/svg', { params, parseAs: 'text' }));
      return `data:image/svg+xml,${encodeURIComponent(drawing)}`;
    },
  });
}

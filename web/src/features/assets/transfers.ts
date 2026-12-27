import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useSendAsset } from './assetEvents';
import { assetRoot, useOrgId } from './assets';

type Schemas = components['schemas'];
export type AssetTransferItem = Schemas['AssetTransferItem'];
export type AssetTransferStatus = Schemas['AssetTransferStatus'];
export type SerialChoice = NonNullable<Schemas['SerialChoice']>;

export const TRANSFERS_ADDRESS = '/assets/transfers';
export const TRANSFER_STATUSES = ['Requested', 'Completed', 'Refused', 'Cancelled'] as const satisfies readonly AssetTransferStatus[];
export const SERIAL_CHOICES = ['Keep', 'Replace', 'Clear'] as const satisfies readonly SerialChoice[];

/** The new site has another asset with the same serial number, so somebody has to decide. */
export const SERIAL_CLASH = 'asset_transfer.serial_clash';

export function useAssetTransfers({ site, asset, status, page }: {
  site: string | null; asset: string | null; status: AssetTransferStatus | null; page: number;
}) {
  const orgId = useOrgId();
  const query = {
    ...(site && { facilityId: site }), ...(asset && { assetId: asset }), ...(status && { status }), page, pageSize: PAGE_SIZE,
  };
  return useQuery({
    queryKey: [...assetRoot(orgId), 'transfers', query],
    queryFn: ({ signal }) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/asset-transfers', { params: { path: { orgId }, query }, signal }))
    ),
    placeholderData: (previous) => previous,
  });
}

/** The steps of a move between two sites. The second acceptance moves the asset. */
export function useTransferSteps() {
  const orgId = useOrgId();
  const send = useSendAsset();
  return {
    request: (body: Schemas['NewAssetTransfer']) => send('request move', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/asset-transfers', { params: { path: { orgId } }, headers, body }))
    )),
    accept: (id: string, body: Schemas['TransferAcceptance']) => send(`accept move ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/asset-transfers/{id}/accept', { params: { path: { orgId, id } }, headers, body }))
    )),
    refuse: (id: string, body: Schemas['TransferClosing']) => send(`refuse move ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/asset-transfers/{id}/refuse', { params: { path: { orgId, id } }, headers, body }))
    )),
    cancel: (id: string, body: Schemas['TransferClosing']) => send(`cancel move ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/asset-transfers/{id}/cancel', { params: { path: { orgId, id } }, headers, body }))
    )),
  };
}

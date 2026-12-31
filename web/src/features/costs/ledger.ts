import type { BadgeProps } from '@astryxdesign/core/Badge';
import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { costsRoot, given, useSendCost } from './costs';

type Schemas = components['schemas'];
export type LedgerItem = Schemas['LedgerItem'];
export type LedgerState = Schemas['LedgerState'];

export const LEDGER_ADDRESS = '/ledger-lines';

export const LEDGER_STATES = ['Waiting', 'Accepted', 'Refused', 'Failed'] as const satisfies readonly LedgerState[];
export const LEDGER_TONES: Readonly<Record<LedgerState, BadgeProps['variant']>> = {
  Waiting: 'info', Accepted: 'success', Refused: 'error', Failed: 'error',
};

/** Which lines are shown. Everything is optional. */
export interface LedgerFilter { workOrderId: string | null; state: LedgerState | null; facilityId: string | null }

/** Whether the server takes this line once more. The others are on their way or already in the ledger. */
export const isRepeatable = ({ state }: LedgerItem) => state === 'Refused' || state === 'Failed';

/** The lines are read again after every change of the costs, because they stand under the same root. */
export function useLedgerLines(filter: LedgerFilter, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...costsRoot(orgId), 'ledger', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/ledger-lines', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** Sends one line again. The other lines of the work stay as they are. */
export function useRepeatLine() {
  const orgId = useOrgId();
  const send = useSendCost();
  return ({ id, version }: LedgerItem) => send(`ledger repeat ${id}`, { version }, (headers) => (
    unwrap(api.POST('/api/v1/orgs/{orgId}/ledger-lines/{id}/repeat', { params: { path: { orgId, id } }, headers, body: { version } }))
  ));
}

import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { stockRoot } from './parts';

type Schemas = components['schemas'];
export type PartSupply = Schemas['PartSupplyDetails'];
export type PartStore = Schemas['PartStore'];
export type SupplyNeed = Schemas['SupplyNeed'];
export type SupplyOption = Schemas['SupplyOption'];

/** Where a part comes from. With a store and a quantity also what is missing there, and the ways to get it. */
export function usePartSupply(id: string, need: { warehouseId: string; quantity: number } | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...stockRoot(orgId), 'supply', id, need],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/parts/{id}/supply', {
      params: { path: { orgId, id }, query: need ?? {} }, signal,
    })),
    placeholderData: (previous) => previous,
  });
}

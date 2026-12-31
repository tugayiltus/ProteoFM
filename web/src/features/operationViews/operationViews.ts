import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { oneOf, useOrgId } from '../assets/assets';
import { reportRoot } from '../reports/reports';

export type OperationViewItem = components['schemas']['OperationViewItem'];

export const OPERATIONS_ADDRESS = '/reports/operations';
export const viewAddress = (id: string) => `${OPERATIONS_ADDRESS}/${id}`;

/** The views that have a name in every language. */
const VIEW_IDS = ['OP01', 'OP02', 'OP03', 'OP04', 'OP05', 'OP06', 'OP07', 'OP08', 'OP09', 'OP10', 'OP11'] as const;
export const knownView = (id: string) => oneOf(VIEW_IDS, id);

/** The figures count work orders, so they are read again together with them. */
export const operationRoot = (orgId: string) => [...reportRoot(orgId), 'operations'] as const;

/** Every operation view that there is, also the ones that this person cannot open. */
export function useOperationViews() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...operationRoot(orgId), 'list'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/reports/operations', { params: { path: { orgId } }, signal })),
  });
}

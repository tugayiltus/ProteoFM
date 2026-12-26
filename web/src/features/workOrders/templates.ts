import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE, type StateFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';

export type WorkOrderTemplateItem = components['schemas']['WorkOrderTemplateItem'];

const templates = (orgId: string) => ['orgs', orgId, 'work-order-templates'] as const;

export function useTemplates({ search, state, page }: { search: string; state: StateFilter; page: number }) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), ...(state && { active: state === 'active' }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...templates(orgId), query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-order-templates', { params: { path: { orgId }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** One template, for whoever plans work. */
export function useTemplate(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...templates(orgId), 'one', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-order-templates/{id}', {
      params: { path: { orgId, id: id ?? '' } }, signal,
    })),
    enabled: id !== null,
  });
}

export function useRefreshTemplates() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: templates(orgId) });
}

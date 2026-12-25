import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useKept } from '../../shell/useKept';
import { useOrgId } from '../assets/assets';
import type { PeopleQuestion, PersonItem } from '../members/PeoplePicker';
import { PEOPLE_PAGE_SIZE } from '../members/members';
import { workOrderRoot } from './workOrders';

export type CommentItem = components['schemas']['CommentItem'];

/** The comments on the work, the latest first. */
export function useComments(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'comments', id, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/comments', { params: { path: { orgId, id }, query }, signal })),
    placeholderData: keepPreviousData,
  });
}

/** The other people who see the work. */
export function useCandidates(id: string, { search, page }: PeopleQuestion) {
  const orgId = useOrgId();
  const query = { ...(search.trim() && { search: search.trim() }), page, pageSize: PEOPLE_PAGE_SIZE };
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'candidates', id, query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/mention-candidates', {
      params: { path: { orgId, id }, query }, signal,
    })),
    placeholderData: keepPreviousData,
  });
}

interface UnconfirmedComment { text: string; people: readonly PersonItem[] }

/** A comment that was sent and whose answer is missing. It outlives its dialog, so that nobody writes it a second time by mistake. */
export const useUnconfirmedComment = (id: string) => useKept<UnconfirmedComment>(useOrgId(), 'comment', id);

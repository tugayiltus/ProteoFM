import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';

export type ApprovalItem = components['schemas']['ApprovalItem'];
export type ApprovalStep = components['schemas']['ApprovalStepItem'];

/** The step that somebody is asked for now. Without one the request waits for the last decision. */
export const openStepOf = ({ steps }: ApprovalItem) => steps.find(({ openedAt, decidedAt }) => openedAt !== null && decidedAt === null);

/** While the approver can decide in time, nobody else may give the step away. */
export const mayActOn = (step: ApprovalStep, readAt: number) => (
  step.isMine || !step.mayDecide || (step.dueAt !== null && Date.parse(step.dueAt) < readAt)
);

const DAY_MS = 86_400_000;

/** For how many days a request has waited at least. */
export const AGES = ['1', '3', '7'] as const;
export type Age = (typeof AGES)[number];

const approvalRoot = (orgId: string) => ['orgs', orgId, 'approvals'] as const;

interface Filter { search: string; site: string | null; category: string | null; department: string | null; isMine: boolean; age: Age | null; page: number }

export function useApprovals({ search, site, category, department, isMine, age, page }: Filter) {
  const orgId = useOrgId();
  const query = {
    ...(search.trim() && { search: search.trim() }),
    ...(site && { facilityId: site }),
    ...(category && { categoryId: category }),
    ...(department && { departmentId: department }),
    ...(isMine && { waitingForMe: true }),
    page,
    pageSize: PAGE_SIZE,
  };
  return useQuery({
    // The age stands in the key, because the time that it means changes with every reading.
    queryKey: [...approvalRoot(orgId), query, age],
    queryFn: ({ signal }) => {
      const before = age && { createdBefore: new Date(Date.now() - Number(age) * DAY_MS).toISOString() };
      return unwrap(api.GET('/api/v1/orgs/{orgId}/approvals', { params: { path: { orgId }, query: { ...query, ...before } }, signal }));
    },
    refetchInterval: ({ state }) => (
      pauseWhileChecked(state.data?.items.flatMap(({ files }) => files.map(({ scanState }) => scanState)))
    ),
    placeholderData: keepPreviousData,
  });
}

export function useRefreshApprovals() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: approvalRoot(orgId) });
}

/** Who sent the request. A guest has no name here. */
export const requesterOf = (t: TFunction, { isGuest, requesterName }: Pick<ApprovalItem, 'isGuest' | 'requesterName'>) => (
  isGuest ? t('approvals.guest') : requesterName
);

/** Who reads a text that is meant for the person who asked. A guest only sees the state. */
export const requesterReads = ({ isGuest }: ApprovalItem) => (isGuest ? 'approvals.guestReads' : 'approvals.requesterReads');

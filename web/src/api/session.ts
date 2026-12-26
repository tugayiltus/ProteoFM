import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { openChoice } from '../i18n';
import { keptWork } from '../keptWork';
import { leaveTo } from '../leave';
import { api, forgetToken, unwrap } from './client';
import { accountKey, isSessionEnd } from './queries';
import type { components } from './schema';

export type Account = components['schemas']['Account'];
export type Permission = components['schemas']['Permission'];

const FRESH_MS = 60_000;

async function readAccount(): Promise<Account | null> {
  try {
    return await unwrap(api.GET('/api/v1/me'));
  } catch (error) {
    if (isSessionEnd(error)) {
      return null;
    }

    throw error;
  }
}

/** The signed-in person, or null without a session. */
export const useAccount = () => useQuery({ queryKey: accountKey, queryFn: readAccount, staleTime: FRESH_MS });

export const isAllowed = (account: Account, permission: Permission) =>
  account.permissions.some((scope) => scope.permission === permission && scope.facilityIds === null);

/** Whether the person has the permission in this site. */
export const isAllowedIn = (account: Account, permission: Permission, facilityId: string) =>
  account.permissions.some((scope) => scope.permission === permission && (scope.facilityIds?.includes(facilityId) ?? true));

/** Whether the person has the permission in at least one site. */
export const isAllowedSomewhere = (account: Account, permission: Permission) =>
  account.permissions.some((scope) => scope.permission === permission);

/** What to do after the server has started or ended a session. Nothing of the earlier person stays in memory. */
export function useSession() {
  const client = useQueryClient();
  const navigate = useNavigate();
  const end = async () => {
    forgetToken();
    openChoice.forget();
    await navigate('/sign-in');
    client.clear();
  };
  return {
    /** The server has already ended the session. Unsaved work stays in this tab for the same person. */
    end,
    enter: async (address: string) => {
      forgetToken();
      client.removeQueries({ type: 'inactive' });
      await client.resetQueries();
      await navigate(address);
    },
    /** The person leaves on purpose, so nothing of the unsaved work stays either. */
    signOut: async (account: Account) => {
      const answer = account.provider?.kind === 'Oidc'
        ? await unwrap(api.POST('/api/v1/auth/oidc/{providerId}/logout', { params: { path: { providerId: account.provider.id } } }))
        : await unwrap(api.POST('/api/v1/auth/sign-out'));
      keptWork.forgetAll();
      await end();
      if (answer?.logoutUrl) {
        leaveTo(answer.logoutUrl);
      }
    },
  };
}

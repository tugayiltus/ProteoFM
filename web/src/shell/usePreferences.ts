import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../api/client';
import type { components } from '../api/schema';
import { useSignedIn } from './useSignedIn';

export type Preferences = components['schemas']['UserPreferences'];
export type DateFormat = Preferences['dateFormat'];
export type WeekStart = Preferences['weekStart'];
export type FirstDay = Exclude<WeekStart, 'Language'>;

/** What holds until the server has answered, and for a person who has chosen nothing. */
export const DEFAULT_PREFERENCES: Preferences = { dateFormat: 'Language', weekStart: 'Language' };

export const preferencesKey = (orgId: string) => ['orgs', orgId, 'user-preferences'] as const;

/** How the signed-in person wants to see dates. Only this person changes it, so one answer lasts for the whole visit. */
export function usePreferences() {
  const { organization: { id: orgId }, vendorId } = useSignedIn();
  return useQuery({
    // The server keeps these only for members. A person of a vendor sees dates as the language writes them.
    enabled: vendorId === null,
    queryKey: preferencesKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/user-preferences', { params: { path: { orgId } } })),
    staleTime: Infinity,
  });
}

/** The first day of a week on the screen. In each language of the app a week starts on Monday, until the person chooses another day. */
export function useFirstDay(): FirstDay {
  const { weekStart } = usePreferences().data ?? DEFAULT_PREFERENCES;
  return weekStart === 'Language' ? 'Monday' : weekStart;
}

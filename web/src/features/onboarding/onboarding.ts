import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api, forgetToken, unwrap } from '../../api/client';
import { accountKey } from '../../api/queries';
import type { components } from '../../api/schema';

export type OnboardingState = components['schemas']['OnboardingState'];
export type OpenedOrganization = components['schemas']['OpenedOrganization'];

export const NEW_ORGANIZATION = '/organizations/new';

export const onboardingKey = (attempt: string) => ['onboarding', attempt] as const;

/** Whether people may open an organization themselves in this installation. */
export const useRegistrationStatus = () => useQuery({
  queryKey: ['registration'],
  queryFn: () => unwrap(api.GET('/api/v1/registration')),
  staleTime: Infinity,
});

/** Whose address the code of an email confirms. */
export const useRegistrationPreview = (code: string) => useQuery({
  queryKey: ['registration', 'preview', code],
  queryFn: () => unwrap(api.POST('/api/v1/registration/preview', { body: { code } })),
  staleTime: Infinity,
});

/** The person who opens an organization, and what this attempt has opened already. */
export const useOnboarding = (attempt: string) => useQuery({
  queryKey: onboardingKey(attempt),
  queryFn: () => unwrap(api.GET('/api/v1/onboarding', { params: { query: { attempt } } })),
});

/** Goes on with the confirmed person. Nothing of an earlier person stays in memory. The used code is not asked about again. */
export function useStartOnboarding() {
  const client = useQueryClient();
  const navigate = useNavigate();
  return async () => {
    forgetToken();
    client.removeQueries({ type: 'inactive' });
    client.removeQueries({ queryKey: accountKey });
    await navigate(NEW_ORGANIZATION);
  };
}

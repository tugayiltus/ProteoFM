import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';

export type AssistanceSettings = components['schemas']['AssistanceSettingsItem'];
export type AssistanceState = components['schemas']['AssistanceState'];

/** The two kinds of help. Each has a server of its own and is turned on by itself. */
export const SERVERS = ['transcription', 'drafting'] as const;
export type ServerName = (typeof SERVERS)[number];

/** The longest texts that the server keeps. */
export const LONGEST = { address: 500, key: 500 } as const;

export const settingsKey = (orgId: string) => ['orgs', orgId, 'settings', 'assistance'] as const;

export function useAssistanceSettings() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: settingsKey(orgId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/assistance', { params: { path: { orgId } }, signal })),
  });
}

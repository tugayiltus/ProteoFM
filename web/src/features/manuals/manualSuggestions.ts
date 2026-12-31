import { useMutation, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { LOCALES } from '../../i18n';
import { useOrgId } from '../assets/assets';
import { pauseWhileChecked } from '../files/files';
import { manualsRoot, useSendManual } from './manuals';

type Schemas = components['schemas'];

export type ManualSuggestionItem = Schemas['ManualSuggestionItem'];
export type SuggestedStep = Schemas['SuggestedStep'];
type ManualStepCopy = Schemas['ManualStepCopy'];

export const manualSuggestionAddress = (id: string) => `/manual-suggestions/${id}`;

/** The time to the next reading in milliseconds, as long as the server still reads the manual. */
const READING_PAUSE = 3000;

/** The manuals of exactly the brand and model of an asset, or the reason why no step can come from one. */
export function useAssetManuals(assetId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...manualsRoot(orgId), 'asset', assetId],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/assets/{id}/manuals', { params: { path: { orgId, id: assetId } } })),
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.manuals.map(({ file }) => file?.scanState ?? null)),
  });
}

export function useManualSuggestion(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...manualsRoot(orgId), 'suggestion', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/manual-suggestions/{id}', { params: { path: { orgId, id } } })),
    refetchInterval: ({ state }) => (state.data?.state === 'Waiting' ? READING_PAUSE : false),
  });
}

/** Asks for the steps of one manual and opens the answer. Gives null when an earlier try had arrived already. */
export function useAskForSteps(assetId: string) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const navigate = useNavigate();
  const send = useSendManual();
  const language = LOCALES.find((locale) => locale === i18n.language) ?? LOCALES[0];
  return useMutation({
    mutationFn: (manualId: string) => {
      const body = { assetId, manualId, language };
      return send(['manual steps', orgId, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/manual-suggestions', { params: { path: { orgId } }, body, headers }))
      ));
    },
    onSuccess: (started) => {
      if (started) {
        void navigate(manualSuggestionAddress(started.id));
      }
    },
  });
}

/** Copies the chosen steps into the draft of a procedure. A suggestion gives its steps only once, and nothing is published. */
export function useCopySteps(id: string) {
  const orgId = useOrgId();
  const send = useSendManual();
  return (body: ManualStepCopy) => send(['copy manual steps', orgId, id, body], (headers) => (
    unwrap(api.POST('/api/v1/orgs/{orgId}/manual-suggestions/{id}/copy', { params: { path: { orgId, id } }, body, headers }))
  ));
}

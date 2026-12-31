import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import type { components } from '../../api/schema';
import { LOCALES } from '../../i18n';
import { useOrgId } from '../assets/assets';
import { fileBody } from '../files/files';

export type Transcript = components['schemas']['TranscriptItem'];
type NewRequest = components['schemas']['NewRequest'];

/** The time to the next reading in milliseconds, as long as the server still writes. */
const WRITING_PAUSE = 3000;
const isMissing = (error: unknown) => error instanceof ApiError && error.code === 'not_found';

const transcriptKey = (orgId: string, id: string | null) => ['orgs', orgId, 'transcripts', id] as const;

/** The recording that a request or a suggestion was made from. Null when the work has none. */
export function useWorkTranscript(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: ['orgs', orgId, 'work-orders', id, 'transcript'],
    queryFn: async ({ signal }): Promise<Transcript | null> => {
      try {
        return await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/transcript', { params: { path: { orgId, id } }, signal }));
      } catch (error) {
        if (isMissing(error)) {
          return null;
        }

        throw error;
      }
    },
  });
}

/** What was typed before stays, and the words of the recording come after it. */
export const withWords = (typed: string, words: string) => [typed.trim(), words].filter(Boolean).join('\n');

/**
 * One recording from the first sound to the words that a person has read. It lives above the forms, so it stays when the person
 * changes to another one. The sound leaves the computer when they ask for the words, or at last when they send the form.
 */
export function useRecordedWords() {
  const orgId = useOrgId();
  const client = useQueryClient();
  const { i18n } = useTranslation();
  const [language, setLanguage] = useState<string>(() => LOCALES.find((locale) => locale === i18n.language) ?? LOCALES[0]);
  const [sound, setSound] = useState<File | null>(null);
  const [id, setId] = useState<string | null>(null);
  const [takenId, setTakenId] = useState<string | null>(null);
  // Without an answer nobody knows whether the request has arrived. The next try is the same one then, with the same version.
  const sentVersion = useRef<number | null>(null);
  const transcript = useQuery({
    queryKey: transcriptKey(orgId, id),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/transcripts/{id}', { params: { path: { orgId, id: id ?? '' } }, signal })),
    enabled: id !== null,
    refetchInterval: ({ state }) => (state.data?.state === 'Waiting' ? WRITING_PAUSE : false),
  });
  const upload = useMutation({
    mutationFn: async ({ file, categoryId }: { file: File; categoryId: string | null }) => {
      const item = await unwrap(api.POST('/api/v1/orgs/{orgId}/transcripts', {
        params: { path: { orgId }, query: { name: file.name, language, ...(categoryId && { categoryId }) } }, ...fileBody(file),
      }));
      client.setQueryData(transcriptKey(orgId, item.id), item);
      setId(item.id);
      return item.id;
    },
  });
  const discard = useMutation({
    mutationFn: async () => {
      if (id !== null) {
        try {
          await unwrap(api.DELETE('/api/v1/orgs/{orgId}/transcripts/{id}', { params: { path: { orgId, id } } }));
        } catch (error) {
          // The server throws an old draft away by itself.
          if (!isMissing(error)) {
            throw error;
          }
        }
      }

      upload.reset();
      sentVersion.current = null;
      setSound(null);
      setId(null);
    },
  });
  /** The id of the recording on the server, or null when nothing was recorded. */
  const keep = async (categoryId: string | null) => id ?? (sound ? upload.mutateAsync({ file: sound, categoryId }) : null);
  const readVersion = async (draftId: string) => {
    const { version } = await unwrap(api.GET('/api/v1/orgs/{orgId}/transcripts/{id}', { params: { path: { orgId, id: draftId } } }));
    return version;
  };
  return {
    sound,
    language,
    setLanguage,
    setSound: (file: File | null) => {
      upload.reset();
      setSound(file);
    },
    isKept: id !== null,
    transcript,
    upload,
    discard,
    keep,
    /** The words that the machine wrote and no form has taken yet. */
    newWords: transcript.data?.state === 'Done' && takenId !== id ? transcript.data.text : null,
    markTaken: () => setTakenId(id),
    /** Saves the corrected words with the recording. */
    correct: async (draftId: string, text: string) => unwrap(api.PUT('/api/v1/orgs/{orgId}/transcripts/{id}', {
      params: { path: { orgId, id: draftId } }, body: { text, version: await readVersion(draftId) },
    })),
    /** Sends the request. With a recording it also confirms the words that stand in it. */
    send: async (request: NewRequest, draftId: string | null, headers: Record<string, string>) => {
      const params = { path: { orgId } };
      if (draftId === null) {
        return unwrap(api.POST('/api/v1/orgs/{orgId}/requests', { params, headers, body: request }));
      }

      const version = sentVersion.current ?? await readVersion(draftId);
      sentVersion.current = version;
      try {
        return await unwrap(api.POST('/api/v1/orgs/{orgId}/transcripts/{id}/confirm', {
          params: { path: { orgId, id: draftId } }, headers, body: { version, request },
        }));
      } catch (error) {
        // A refusal is an answer. The words of the machine can have raised the version since then.
        if (!isPassing(error)) {
          sentVersion.current = null;
        }

        throw error;
      }
    },
  };
}

export type RecordedWords = ReturnType<typeof useRecordedWords>;

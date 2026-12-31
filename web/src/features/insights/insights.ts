import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { LOCALES } from '../../i18n';
import { useOrgId } from '../assets/assets';

type Schemas = components['schemas'];

export type InsightItem = Schemas['InsightItem'];
export type InsightFact = Schemas['InsightFact'];
export type InsightNote = Schemas['InsightNote'];
export type InsightOrder = Schemas['InsightOrder'];
type InsightKind = Schemas['InsightKind'];

export const INSIGHTS_ADDRESS = '/insights';
export const insightAddress = (id: string) => `${INSIGHTS_ADDRESS}/${id}`;

/** What is explained: one measurement or one report with its filter, or one inspection. */
export type InsightSubject = Pick<InsightOrder, 'meterId' | 'inspectionId' | 'reportId' | 'from' | 'to' | 'facilityId' | 'teamId' | 'assetId'>;

/** The page that shows what would be sent. Nothing is sent before a second step on that page. */
export function newInsightAddress({ meterId, inspectionId, reportId, from, to, facilityId, teamId, assetId }: InsightSubject) {
  const named = Object.entries({
    measurement: meterId, inspection: inspectionId, report: reportId, from, to, site: facilityId, team: teamId, asset: assetId,
  }).filter((entry): entry is [string, string] => Boolean(entry[1]));
  return `${INSIGHTS_ADDRESS}/new?${new URLSearchParams(named)}`;
}

/** The server also names each question without an answer as a fact. The pages list those apart. */
const UNANSWERED_KEY = 'open';

export const knownFacts = (facts: readonly InsightFact[]) => facts.filter(({ key }) => key !== UNANSWERED_KEY).map(({ text }) => text);

export const insightRoot = (orgId: string) => ['orgs', orgId, 'insights'] as const;

/** A run that never exists. */
const NO_RUN = '00000000-0000-0000-0000-000000000000';
/** The switch changes seldom, so one answer serves all pages that a person visits after each other. */
const SWITCH_FRESH_MS = 300_000;

const CONFLICT = 409;
const REPLAYED = 'idempotency.replayed';

const codeOf = (error: unknown) => (error instanceof ApiError ? error.code : null);

/**
 * Whether the organization offers explanations. Only an administrator can read the switch itself. Every other person learns it from the
 * answer about a run that never exists: the server looks at the switch before it looks for the run.
 */
export function useOffersInsights(isAllowed: boolean) {
  const orgId = useOrgId();
  const { data = false } = useQuery({
    queryKey: [...insightRoot(orgId), 'switch'],
    queryFn: async ({ signal }) => {
      try {
        await unwrap(api.GET('/api/v1/orgs/{orgId}/insights/{id}', { params: { path: { orgId, id: NO_RUN } }, signal }));
      } catch (error) {
        const code = codeOf(error);
        if (code !== 'not_found' && code !== 'insight.off') {
          throw error;
        }

        return code === 'not_found';
      }

      return true;
    },
    enabled: isAllowed,
    staleTime: SWITCH_FRESH_MS,
  });
  return isAllowed && data;
}

/** A run takes a while. The page asks this often until it has an answer. */
const WAITING_MS = 3000;

/** One run. Only the person who started it can read it. */
export function useInsight(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...insightRoot(orgId), 'run', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/insights/{id}', { params: { path: { orgId, id } }, signal })),
    refetchInterval: ({ state: { data } }) => (data?.state === 'Waiting' && data.decision === 'Open' ? WAITING_MS : false),
  });
}

/** Where a note stands. */
export interface NoteSource { meterId?: string; inspectionId?: string; reportId?: string }

/** The accepted notes of one source. They are read whether or not the organization still offers explanations. */
export function useInsightNotes(source: NoteSource) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...insightRoot(orgId), 'notes', source],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/insights/notes', { params: { path: { orgId }, query: source }, signal })),
  });
}

/** Reads the runs and the notes again, wherever they are shown. */
export function useRefreshInsights() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: insightRoot(orgId) });
}

/** What a run was about. The same subject starts a new one. */
export function subjectOfRun({ meterId, inspectionId, report, from, to }: InsightItem): InsightSubject {
  if (meterId) {
    return { meterId, from, to };
  }

  return inspectionId ? { inspectionId } : { reportId: report?.id, from, to, facilityId: report?.facilityId, teamId: report?.teamId, assetId: report?.assetId };
}

const kindOf = ({ meterId, inspectionId }: InsightSubject): InsightKind => {
  if (meterId) {
    return 'Measurement';
  }

  return inspectionId ? 'Inspection' : 'Report';
};

/** What would be sent. It stays as the person reads it until they ask for it again, because the start needs exactly this data. */
export function useInsightPreview(subject: InsightSubject) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const language = LOCALES.find((locale) => locale === i18n.language) ?? LOCALES[0];
  const order: InsightOrder = { kind: kindOf(subject), ...subject, language };
  const preview = useQuery({
    queryKey: [...insightRoot(orgId), 'preview', order],
    queryFn: ({ signal }) => unwrap(api.POST('/api/v1/orgs/{orgId}/insights/preview', { params: { path: { orgId } }, body: order, signal })),
    staleTime: Infinity,
    gcTime: 0,
  });
  return { ...preview, order };
}

/** Sends the facts of a preview and opens the page of the run. */
export function useStartInsight() {
  const orgId = useOrgId();
  const navigate = useNavigate();
  return useMutation({
    mutationFn: async (body: Schemas['NewInsight']) => {
      let started: string | undefined;
      await sendOnce([orgId, 'insight', body], async (headers) => {
        // The answer to a repeated try has no run in it, but it names the address of the first one.
        const answer = api.POST('/api/v1/orgs/{orgId}/insights', { params: { path: { orgId } }, headers, body }).then((result) => {
          started = result.data?.id ?? result.response.headers.get('Location')?.split('/').at(-1);
          return result;
        });
        await unwrap(answer);
      });
      if (!started) {
        throw new ApiError(CONFLICT, REPLAYED);
      }

      await navigate(insightAddress(started), { replace: true });
    },
  });
}

export const isSourceChanged = (error: unknown) => codeOf(error) === 'insight.source_changed';

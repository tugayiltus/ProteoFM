import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { problem, type FakeApi } from './fakeApi';
import { FAILED } from './inspections';
import { SITE } from './locations';
import { COLD_STORE } from './measurements';
import { NORTH } from './people';
import { COMPLETED_WORK } from './reportCatalogue';
import { NIGHT } from './teams';

type Schemas = components['schemas'];
type Preview = Schemas['InsightPreview'];
type Fact = Schemas['InsightFact'];

export const INSIGHTS = `/orgs/${NORTH.id}/insights`;
export const INSIGHT_PREVIEW = `POST ${INSIGHTS}/preview`;
export const INSIGHT_START = `POST ${INSIGHTS}`;
/** The question by which a page finds out whether explanations are on. */
export const INSIGHT_SWITCH = `GET ${INSIGHTS}/00000000-0000-0000-0000-000000000000`;

const READ_AT = '2026-12-31T08:00:00Z';
const fact = (key: string, text: string, more: Partial<Fact> = {}): Fact => ({ key, text, number: null, unit: null, subject: null, ...more });
/** The server puts the question before the facts, and nothing else. */
const promptOf = (facts: readonly Fact[]) => ['Name possible explanations for these facts.', ...facts.map(({ text }) => `- ${text}`)].join('\n');

const previewOf = (facts: Fact[], more: Partial<Preview>): Preview => ({
  kind: 'Measurement', facilityId: SITE.id, from: null, to: null, unit: null, language: 'en', readAt: READ_AT, facts, unanswered: [], isEnough: true,
  state: 'Waiting', prompt: promptOf(facts), digest: 'digest-1', ...more,
});

/** The cold store became warmer than its limit allows. */
export const COLD_PREVIEW = previewOf([
  fact('measurement', 'Measurement: Cold store temperature'),
  fact('count', 'Readings that count: 12', { number: 12 }),
  fact('highest', 'Highest value: 9 °C', { number: 9, unit: '°C' }),
], { from: '2026-10-02', to: '2026-12-30', unit: '°C' });

export const REPORT_PREVIEW = previewOf([
  fact('report', 'Report: Completed work'), fact('rows', 'Records: 12', { number: 12 }),
], { kind: 'Report', from: '2026-12-06', to: '2027-01-04' });

/** One question of the round stayed open. */
export const ROUND_PREVIEW = previewOf([
  fact('questions', 'Questions: 4', { number: 4 }), fact('failure', 'Failed: Does the pump leak?'), fact('open', 'Without an answer: Pressure'),
], { kind: 'Inspection', unanswered: ['Pressure'] });

export const COLD_ORDER = { kind: 'Measurement', meterId: COLD_STORE.measurement.id, language: 'en' } as const;
export const REPORT_ORDER = {
  kind: 'Report', reportId: COMPLETED_WORK.id, from: REPORT_PREVIEW.from, to: REPORT_PREVIEW.to, facilityId: SITE.id, teamId: NIGHT.id, assetId: BOOSTER.id,
  language: 'en',
} as const;
export const ROUND_ORDER = { kind: 'Inspection', inspectionId: FAILED.id, language: 'en' } as const;

const PREVIEWS = { Measurement: COLD_PREVIEW, Report: REPORT_PREVIEW, Inspection: ROUND_PREVIEW };

/** An organization that has explanations turned on. */
export function onInsights(api: FakeApi): FakeApi {
  return api.on({
    [INSIGHT_SWITCH]: () => problem(404, 'not_found'),
    [INSIGHT_PREVIEW]: (body) => PREVIEWS[(body as Schemas['InsightOrder']).kind],
  });
}

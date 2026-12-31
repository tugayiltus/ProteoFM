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

type Run = Schemas['InsightItem'];

const CREATED_AT = '2026-12-31T08:01:00Z';
const runOf = ({ kind, from, to, unit, language, readAt, facts, unanswered }: Preview, id: string, more: Partial<Run>): Run => ({
  id, kind, meterId: null, inspectionId: null, report: null, from, to, unit, language, readAt, facts, unanswered, state: 'Done', refusal: null,
  model: 'model-7', promptVersion: 1, explanations: [], text: null, decision: 'Open', reason: null, decidedAt: null, createdAt: CREATED_AT, version: 2, ...more,
});

const COLD_GUESSES = ['The door may have stood open.', 'The cooling unit may be too weak for the load.'];

/** The machine has answered, and nobody has decided yet. */
export const COLD_RUN = runOf(COLD_PREVIEW, '0199b3a0-0000-7000-8000-0000000f7001', {
  meterId: COLD_STORE.measurement.id, explanations: COLD_GUESSES, text: COLD_GUESSES.join('\n'),
});
export const WAITING_RUN: Run = { ...COLD_RUN, id: '0199b3a0-0000-7000-8000-0000000f7002', state: 'Waiting', model: null, explanations: [], text: null, version: 1 };
export const ROUND_RUN = runOf(ROUND_PREVIEW, '0199b3a0-0000-7000-8000-0000000f7003', {
  inspectionId: FAILED.id, explanations: ['A worn seal may let water out.'], text: 'A worn seal may let water out.',
});
export const REPORT_RUN = runOf(REPORT_PREVIEW, '0199b3a0-0000-7000-8000-0000000f7004', {
  report: { id: COMPLETED_WORK.id, facilityId: SITE.id, teamId: NIGHT.id, assetId: BOOSTER.id },
  explanations: ['A quiet month may explain it.'], text: 'A quiet month may explain it.',
});

const DECIDED_AT = '2026-12-31T09:00:00Z';
export const ACCEPTED_RUN: Run = { ...ROUND_RUN, id: '0199b3a0-0000-7000-8000-0000000f7005', decision: 'Accepted', decidedAt: DECIDED_AT, version: 3 };
export const REJECTED_RUN: Run = {
  ...COLD_RUN, id: '0199b3a0-0000-7000-8000-0000000f7006', decision: 'Rejected', reason: 'The door is always closed.', decidedAt: DECIDED_AT, version: 3,
};

type Note = Schemas['InsightNote'];

const noteOf = ({ id, kind, from, to, readAt, facts, unanswered, text }: Run, more: Partial<Note> = {}): Note => ({
  id, kind, from, to, readAt, facts, unanswered, text: text ?? '', writtenBy: 'Bora Kaya', writtenAt: DECIDED_AT, ...more,
});
export const COLD_NOTE = noteOf(COLD_RUN);
/** The person who accepted it has left the organization since. */
export const ROUND_NOTE = noteOf(ROUND_RUN, { writtenBy: null });
export const REPORT_NOTE = noteOf(REPORT_RUN);
export const INSIGHT_NOTES = `GET ${INSIGHTS}/notes`;

/** The server gives the notes of the one source that it is asked for. */
export const onNotes = (api: FakeApi) => api.on({
  [INSIGHT_NOTES]: (_body, _path, query) => {
    if (query?.get('meterId') === COLD_RUN.meterId) {
      return [COLD_NOTE];
    }

    if (query?.get('inspectionId') === ROUND_RUN.inspectionId) {
      return [ROUND_NOTE];
    }

    return query?.get('reportId') === REPORT_RUN.report?.id ? [REPORT_NOTE] : [];
  },
});

const RUNS = [COLD_RUN, WAITING_RUN, ROUND_RUN, REPORT_RUN, ACCEPTED_RUN, REJECTED_RUN];
export const runRoute = ({ id }: Run) => `GET ${INSIGHTS}/${id}`;

/** An organization that has explanations turned on. */
export function onInsights(api: FakeApi): FakeApi {
  return api.on({
    [INSIGHT_SWITCH]: () => problem(404, 'not_found'),
    [INSIGHT_PREVIEW]: (body) => PREVIEWS[(body as Schemas['InsightOrder']).kind],
    ...Object.fromEntries(RUNS.map((run) => [runRoute(run), () => run])),
  });
}

/** A run that remembers what a person does with it. An accepted text becomes a note at its measurement. */
export function onChangingRun(api: FakeApi, start: Run): FakeApi {
  let current = start;
  const one = `${INSIGHTS}/${start.id}`;
  const change = (body: unknown, next: Partial<Run>) => {
    if ((body as { version: number }).version !== current.version) {
      return problem(409, 'version.conflict');
    }

    current = { ...current, ...next, version: current.version + 1 };
    return current;
  };
  return api.on({
    [`GET ${one}`]: () => current,
    [INSIGHT_NOTES]: (_body, _path, query) => (current.decision === 'Accepted' && query?.get('meterId') === current.meterId ? [noteOf(current)] : []),
    [`PUT ${one}`]: (body) => change(body, { text: (body as Schemas['InsightChange']).text }),
    [`POST ${one}/accept`]: (body) => change(body, { decision: 'Accepted', decidedAt: DECIDED_AT }),
    [`POST ${one}/reject`]: (body) => change(body, { decision: 'Rejected', decidedAt: DECIDED_AT, reason: (body as Schemas['InsightRefusalReason']).reason }),
  });
}

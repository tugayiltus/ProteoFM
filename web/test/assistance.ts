import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { problem, type FakeApi } from './fakeApi';
import { CLIP } from './files';
import { BUILDING, SITE } from './locations';
import { NORTH } from './people';
import { INSPECTION, WATER } from './workCatalog';
import { PUMP_CHECK } from './workOrders';

type Settings = components['schemas']['AssistanceSettingsItem'];
type Transcript = components['schemas']['TranscriptItem'];

const ORG = `/orgs/${NORTH.id}`;
export const ASSISTANCE = `${ORG}/settings/assistance`;

/** What an organization has before anybody turns something on. */
export const ASSISTANCE_OFF: Settings = {
  transcription: { isOn: false, address: null, hasKey: false },
  drafting: { isOn: false, address: null, hasKey: false },
  explains: false, suggestsSteps: false, sendsSensitive: false, version: 0,
};
export const ASSISTANCE_ON: Settings = {
  transcription: { isOn: true, address: 'https://speech.north.test', hasKey: true },
  drafting: { isOn: true, address: 'https://drafts.north.test', hasKey: false },
  explains: false, suggestsSteps: false, sendsSensitive: false, version: 3,
};

const id = (end: string) => `0199b3a0-0000-7000-8000-0000000f5${end}`;

export const TRANSCRIPTS = `${ORG}/transcripts`;
/** What the machine heard, with a mistake that a person has to find. */
export const HEARD: Transcript = {
  id: id('001'), file: { ...CLIP, id: id('002'), name: 'leak.ogg', contentType: 'audio/ogg' }, language: 'en', state: 'Done',
  machineText: 'The lamp in the boiler room leaks.', text: 'The lamp in the boiler room leaks.', requestId: null,
  createdAt: '2026-12-30T08:00:00Z', version: 2,
};
/** The answers for one recording: how it is kept, and what became of it. */
export const onRecording = (api: FakeApi, transcript: Transcript = HEARD) => api.on({
  [`POST ${TRANSCRIPTS}`]: () => Response.json({ ...transcript, state: 'Waiting', machineText: null, text: '', version: 1 }, { status: 201 }),
  [`GET ${TRANSCRIPTS}/${transcript.id}`]: () => transcript,
  [`DELETE ${TRANSCRIPTS}/${transcript.id}`]: () => undefined,
});
/** A recording that no machine has written down. */
export const notHeard = (state: Transcript['state']): Transcript => ({ ...HEARD, state, machineText: null, text: '' });
export const FULL = problem(409, 'transcript.limit');

type Suggestion = components['schemas']['SuggestionItem'];
type Value = components['schemas']['SuggestionValue'];

export const SUGGESTIONS = `${ORG}/suggestions`;
const drafted = (name: string, value: string | null, more: Partial<Value> = {}): Value => ({
  name, value, label: null, proposed: value, sourceField: 'text', by: 'Machine', confidence: 0.8, isChanged: false, ...more,
});
/** A second pump with the same name, on another floor. */
export const TWIN = { id: id('011'), code: 'P-9', name: BOOSTER.name, place: [{ id: SITE.id, name: SITE.name }], confidence: 0.5 };
/** What the machine made of one sentence. Two pumps have the name that it says. */
export const LEAK_DRAFT: Suggestion = {
  id: id('010'), state: 'Open', draft: 'Done',
  source: { kind: 'Text', id: null, text: 'The booster pump leaks oil at the seal.', version: 1, isCurrent: true },
  facilityId: SITE.id, facilityName: SITE.name,
  fields: [
    drafted('title', 'Seal of the booster pump leaks'),
    drafted('workTypeId', INSPECTION.id, { label: 'Inspection', confidence: 0.4 }),
    drafted('categoryId', WATER.id, { label: WATER.name, by: 'Person', confidence: 1 }),
    drafted('priority', 'High'),
    drafted('summary', 'Oil comes out at the seal of the booster pump.'),
    drafted('symptom', 'Oil at the seal'),
    drafted('steps', 'Lock the pump. Replace the seal.', { by: 'Source' }),
    drafted('assetId', BOOSTER.id, { label: BOOSTER.name, confidence: 0.5 }),
    drafted('locationId', BUILDING.id, { label: BUILDING.name }),
    drafted('departmentId', null),
    drafted('estimateMinutes', '45'),
    drafted('dueAt', null),
  ],
  isAssetDecided: false,
  assets: [{ id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, place: [{ id: SITE.id, name: SITE.name }, { id: BUILDING.id, name: BUILDING.name }], confidence: 0.5 }, TWIN],
  needsChoice: true, missing: [],
  grounds: [
    { kind: 'Work', id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title, text: 'The seal was worn.', isCited: true },
    { kind: 'Procedure', id: id('012'), number: 'PR-4', title: 'Replace a seal', text: 'Close both valves first.', isCited: false },
  ],
  confirmedCause: null, decision: null, createdAt: '2026-12-30T09:00:00Z', version: 4,
};
/** The same draft after a person said which pump it is. */
export const CHOSEN: Suggestion = { ...LEAK_DRAFT, isAssetDecided: true, needsChoice: false, version: 5 };
export const PREVIEW: components['schemas']['SuggestionPreview'] = {
  asset: LEAK_DRAFT.assets[0] ?? null, needsChoice: false, missing: [], team: { id: id('013'), name: 'Night shift' },
  department: null, person: null, startsAt: '2026-12-31T07:00:00Z', endsAt: '2026-12-31T07:45:00Z', refusal: null,
};
export const REFUSED_DRAFT: Suggestion = {
  ...LEAK_DRAFT, id: id('014'), state: 'Rejected', draft: 'Off', source: { ...LEAK_DRAFT.source, kind: 'Picture', text: '' },
  decision: {
    isApproved: false, workOrder: null, isExistingWork: false, reason: 'The pump is already gone.', changes: [], decidedByName: 'Bora Kaya',
    decidedAt: '2026-12-30T10:00:00Z',
  },
};
const row = ({ id: rowId, state, draft, source, facilityId, facilityName, createdAt }: Suggestion, title: string | null) => (
  { id: rowId, state, draft, kind: source.kind, facilityId, facilityName, title, createdAt }
);
export const SUGGESTION_ROWS: components['schemas']['SuggestionListItem'][] = [row(LEAK_DRAFT, 'Seal of the booster pump leaks'), row(REFUSED_DRAFT, null)];

/** The answers for suggestions: a list, one of them and what would happen to it. */
export const onSuggestion = (api: FakeApi, suggestion: Suggestion = LEAK_DRAFT) => api.on({
  [`GET ${SUGGESTIONS}`]: () => ({ items: SUGGESTION_ROWS, total: SUGGESTION_ROWS.length }),
  [`GET ${SUGGESTIONS}/${suggestion.id}`]: () => suggestion,
  [`GET ${SUGGESTIONS}/${suggestion.id}/preview`]: () => ({ ...PREVIEW, needsChoice: suggestion.needsChoice, missing: suggestion.missing }),
  [`POST ${SUGGESTIONS}`]: () => Response.json(suggestion, { status: 201 }),
});

export function onAssistance(api: FakeApi): FakeApi {
  return onSuggestion(onSuggestion(api, REFUSED_DRAFT)).on({ [`GET ${ASSISTANCE}`]: () => ASSISTANCE_ON });
}

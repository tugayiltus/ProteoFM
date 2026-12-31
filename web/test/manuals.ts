import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { MANUAL } from './files';
import { NORTH } from './people';
import { LEAKS, NEW_ROUND, PRESSURE, PUMP_ROUND } from './procedures';

type Schemas = components['schemas'];
type ManualItem = Schemas['ManualItem'];

const id = (end: string) => `0199b3a0-0000-7000-8000-0000000fa${end}`;

export const MANUALS = `/orgs/${NORTH.id}/manuals`;

/** The newest edition of the manual of the booster pump. It is in force, and its file is checked. */
export const THIRD_EDITION: ManualItem = {
  id: id('003'), seriesId: id('002'), title: 'NW 40 service manual', manufacturer: BOOSTER.brand ?? '', model: BOOSTER.model ?? '', edition: '3',
  startsOn: '2026-10-01', endsOn: null, pageCount: 48, isInForce: true, file: MANUAL, replacedById: null, withdrawnAt: null, withdrawalReason: null,
  version: 4,
};
/** The first one of the series. */
export const SECOND_EDITION: ManualItem = {
  ...THIRD_EDITION, id: id('002'), edition: '2', startsOn: '2025-01-01', endsOn: '2026-10-01', isInForce: false, replacedById: THIRD_EDITION.id,
  file: { ...MANUAL, id: id('012'), name: 'second.pdf' }, version: 2,
};
/** Other manuals, one for each thing that can hold for an edition. */
export const WITHDRAWN_MANUAL: ManualItem = {
  ...THIRD_EDITION, id: id('004'), seriesId: id('004'), title: 'Valve guide', model: 'V 2', edition: '1', endsOn: '2026-12-20', isInForce: false, file: null,
  withdrawnAt: '2026-12-20T09:00:00Z', withdrawalReason: 'The torque values are wrong.', version: 3,
};
export const COMING_MANUAL: ManualItem = {
  ...THIRD_EDITION, id: id('005'), seriesId: id('005'), title: 'Fan guide', model: 'F 9', edition: '1', startsOn: '2099-01-01', isInForce: false, file: null,
};
export const ENDED_MANUAL: ManualItem = {
  ...THIRD_EDITION, id: id('006'), seriesId: id('006'), title: 'Boiler guide', model: 'B 7', edition: '1', endsOn: '2026-12-01', isInForce: false,
  file: { ...MANUAL, id: id('016'), name: 'boiler.pdf', scanState: 'Waiting' },
};
/** The next edition is known already, and starts later. */
export const LEAVING_MANUAL: ManualItem = {
  ...THIRD_EDITION, id: id('007'), seriesId: id('007'), title: 'Motor guide', model: 'M 1', edition: '1', endsOn: '2099-01-01', replacedById: id('008'),
};
export const MANUAL_ROWS = [THIRD_EDITION, SECOND_EDITION, WITHDRAWN_MANUAL, COMING_MANUAL, ENDED_MANUAL, LEAVING_MANUAL];

/** A draft whose steps nobody has looked at since the manual ended, and a version that people still work with. */
export const MANUAL_PROCEDURES: Schemas['ManualProcedure'][] = [
  { id: PUMP_ROUND.id, code: PUMP_ROUND.code, title: PUMP_ROUND.title, isActive: true, isInDraft: true, needsReview: true, publishedNumber: 2 },
  { id: NEW_ROUND.id, code: NEW_ROUND.code, title: NEW_ROUND.title, isActive: true, isInDraft: false, needsReview: false, publishedNumber: 1 },
];

const step = (end: string, label: string, page: number, quote: string, isQuoteChecked = false): Schemas['SuggestedStep'] => (
  { id: id(end), label, instructions: null, page, quote, isQuoteChecked }
);
export const OIL_STEP = { ...step('021', 'Check the oil level', 12, 'Check the oil level every week.'), instructions: 'Stop the pump first.' };
export const SEAL_STEP = step('022', 'Look at the seal', 14, 'Look for leaks at the shaft seal.');
export const SUGGESTIONS = `/orgs/${NORTH.id}/manual-suggestions`;
export const FITTING = `/orgs/${NORTH.id}/assets/${BOOSTER.id}/manuals`;

/** What the server read in the manual of the booster pump, and every other way in which that can end. */
export const READ_MANUAL: Schemas['ManualSuggestionItem'] = {
  id: id('030'), assetId: BOOSTER.id, assetCode: BOOSTER.code, assetName: BOOSTER.name, manual: THIRD_EDITION, language: 'en', state: 'Done',
  steps: [OIL_STEP, SEAL_STEP], procedureId: null, copiedAt: null, version: 2,
};
export const WAITING_ANSWER = { ...READ_MANUAL, id: id('031'), state: 'Waiting' as const, steps: [], version: 1 };
export const OFF_ANSWER = { ...WAITING_ANSWER, id: id('032'), state: 'Off' as const };
export const FAILED_ANSWER = { ...READ_MANUAL, id: id('033'), state: 'Failed' as const, steps: [] };
export const EMPTY_ANSWER = { ...READ_MANUAL, id: id('034'), steps: [] };
export const COPIED_ANSWER = { ...READ_MANUAL, id: id('035'), procedureId: PUMP_ROUND.id, copiedAt: '2026-12-30T09:00:00Z', version: 3 };
export const MANUAL_ANSWERS = [READ_MANUAL, WAITING_ANSWER, OFF_ANSWER, FAILED_ANSWER, EMPTY_ANSWER, COPIED_ANSWER];

export const FITTING_MANUALS: Schemas['AssetManuals'] = {
  manufacturer: THIRD_EDITION.manufacturer, model: THIRD_EDITION.model, reason: null, manuals: [THIRD_EDITION],
};

/** Two fields of the pump round came from manuals, and both manuals ended. */
export const DRAFT_SOURCES: Schemas['ProcedureSources'] = {
  version: PUMP_ROUND.version, needsReview: true, manuals: [SECOND_EDITION, WITHDRAWN_MANUAL],
  steps: [
    { fieldId: LEAKS, label: 'Does the pump leak?', manualId: SECOND_EDITION.id, page: OIL_STEP.page, quote: OIL_STEP.quote, isQuoteChecked: false, needsReview: true, reviewedAt: null },
    { fieldId: PRESSURE, label: 'Pressure', manualId: WITHDRAWN_MANUAL.id, page: SEAL_STEP.page, quote: SEAL_STEP.quote, isQuoteChecked: false, needsReview: true, reviewedAt: null },
  ],
};
export const REVIEWED_SOURCES: Schemas['ProcedureSources'] = {
  ...DRAFT_SOURCES, needsReview: false, steps: DRAFT_SOURCES.steps.map((one) => ({ ...one, needsReview: false, reviewedAt: '2026-12-30T10:00:00Z' })),
};

/** The answers for manuals: the list, the editions of one of them, the procedures with its steps, and what a server read in one. */
export function onManuals(api: FakeApi): FakeApi {
  api.on({
    [`GET ${MANUALS}`]: (_body, _path, query) => {
      const series = query?.get('seriesId') ?? null;
      const items = MANUAL_ROWS.filter(({ seriesId }) => series === null || seriesId === series);
      return { items, total: items.length };
    },
  });
  api.on({ [`GET ${FITTING}`]: FITTING_MANUALS });
  for (const answer of MANUAL_ANSWERS) {
    api.on({ [`GET ${SUGGESTIONS}/${answer.id}`]: answer });
  }
  for (const manual of MANUAL_ROWS) {
    api.on({
      [`GET ${MANUALS}/${manual.id}`]: manual,
      [`GET ${MANUALS}/${manual.id}/procedures`]: () => (manual.id === SECOND_EDITION.id ? MANUAL_PROCEDURES : []),
    });
  }

  return api;
}

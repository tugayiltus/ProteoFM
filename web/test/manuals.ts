import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { MANUAL } from './files';
import { NORTH } from './people';
import { NEW_ROUND, PUMP_ROUND } from './procedures';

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

/** The answers for manuals: the list, the editions of one of them and the procedures with its steps. */
export function onManuals(api: FakeApi): FakeApi {
  api.on({
    [`GET ${MANUALS}`]: (_body, _path, query) => {
      const series = query?.get('seriesId') ?? null;
      const items = MANUAL_ROWS.filter(({ seriesId }) => series === null || seriesId === series);
      return { items, total: items.length };
    },
  });
  for (const manual of MANUAL_ROWS) {
    api.on({
      [`GET ${MANUALS}/${manual.id}`]: manual,
      [`GET ${MANUALS}/${manual.id}/procedures`]: () => (manual.id === SECOND_EDITION.id ? MANUAL_PROCEDURES : []),
    });
  }

  return api;
}

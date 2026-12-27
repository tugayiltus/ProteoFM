import type { components } from '../src/api/schema';
import { type FakeApi, problem, type Handler, type Reply } from './fakeApi';
import { NORTH } from './people';
import { INSPECTION } from './workCatalog';

type Schemas = components['schemas'];
type ProcedureItem = Schemas['ProcedureItem'];
type Field = Schemas['ProcedureField'];
type FieldState = Schemas['FieldState'];
type Fault = Schemas['ProcedureFault'];
type Definition = Schemas['ProcedureDefinition'];
type FileItem = Schemas['FileItem'];
type PublishedProcedureItem = Schemas['PublishedProcedureItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000001${last}`;

export const PROCEDURES = `/orgs/${NORTH.id}/procedures`;

export const PUMP_ROUND: ProcedureItem = {
  id: id('a1'), code: 'PMP-1', title: 'Pump round', description: 'Every week.', sector: 'Industry', subSector: 'Water',
  assetCategory: { id: id('b1'), code: 'PUMP', name: 'Pumps' }, workType: INSPECTION, isActive: true, publishedNumber: 2, origin: null, version: 7,
};
/** Has the same title as another one, and was never published. */
export const NEW_ROUND: ProcedureItem = {
  ...PUMP_ROUND, id: id('a2'), code: 'PMP-2', description: '', sector: null, subSector: null, assetCategory: null, workType: null, publishedNumber: null, version: 1,
};
export const OLD_ROUND: ProcedureItem = { ...PUMP_ROUND, id: id('a3'), code: 'OLD-1', title: 'Old round', isActive: false, publishedNumber: 1, version: 3 };

export const LEAKS = id('c1');
export const CAUSE = id('c2');
export const PRESSURE = id('c3');
export const HANDED_OVER = id('c4');
export const CHECKS = id('d1');
export const CLOSING = id('d2');

const FIELDS: Field[] = [
  { type: 'yesNo', id: LEAKS, itemCode: '1.1', phase: 'Work', label: 'Does the pump leak?', instructions: 'Look below the seal.', isRequired: true },
  { type: 'text', id: CAUSE, phase: 'Work', label: 'Where does it leak?', isRequired: true, visibleWhen: { type: 'boolean', fieldId: LEAKS, value: true } },
  { type: 'number', id: PRESSURE, phase: 'Work', label: 'Pressure', unit: 'bar', precision: 1, minimum: 0, maximum: 16, expected: { minimum: 2, maximum: 6 } },
];

export const FORM: Definition = {
  sections: [
    { id: CHECKS, number: '3', title: 'Checks', fields: FIELDS },
    { id: CLOSING, title: 'Closing', fields: [{ type: 'checkbox', id: HANDED_OVER, phase: 'HandOver', label: 'The room is clean' }] },
  ],
};

export const VERSIONS: PublishedProcedureItem[] = [
  { number: 2, title: 'Pump round', description: 'Every week.', publishedAt: '2026-12-01T08:00:00Z' },
  { number: 1, title: 'First pump round', description: '', publishedAt: '2026-11-01T08:00:00Z' },
];

export const versionIdOf = (number: number) => id(`e${number}`);

/** Stands for the evaluation of the server: a leak asks for its place, and a high pressure is marked. */
export function evaluate({ answers }: { answers: Schemas['ProcedureAnswer'][] }, definition = FORM): Schemas['ProcedureEvaluation'] {
  const given = new Map(answers.map((answer) => [answer.fieldId, answer]));
  const leaks = given.get(LEAKS);
  const pressure = given.get(PRESSURE);
  const state = (fieldId: string, more: Partial<FieldState> = {}): FieldState => ({
    fieldId, phase: 'Work', isVisible: true, isRequired: false, fault: null, isOutsideExpected: false, ...more,
  });
  const isLeaking = leaks?.type === 'boolean' && leaks.value;
  const known = [LEAKS, CAUSE, PRESSURE, HANDED_OVER];
  const others = definition.sections.flatMap(({ fields }) => fields).filter(({ id: field }) => !known.includes(field));
  return {
    fields: [
      state(LEAKS, { isRequired: true, fault: leaks ? null : 'Missing' }),
      state(CAUSE, { isVisible: isLeaking, isRequired: isLeaking, fault: isLeaking && !given.has(CAUSE) ? 'Missing' : null }),
      state(PRESSURE, { isOutsideExpected: pressure?.type === 'number' && pressure.value > 6 }),
      state(HANDED_OVER, { phase: 'HandOver' }),
      ...others.map(({ id: field, phase }) => state(field, { phase })),
    ],
    unknownFieldIds: [],
  };
}

interface Start { files?: FileItem[]; item?: ProcedureItem; definition?: Definition; check?: (definition: Definition) => Fault[] }

/** The library as a picker asks it: two procedures at first, and only the pump round for a typed text. */
export function offerTwoProcedures(api: FakeApi) {
  const list = `GET ${PROCEDURES}`;
  const fan: ProcedureItem = { ...PUMP_ROUND, id: id('a4'), code: 'FAN-1', title: 'Fan round' };
  return api.on({
    [list]: () => {
      const items = api.asked(list).at(-1)?.includes('search=') ? [PUMP_ROUND] : [fan, PUMP_ROUND];
      return { items, total: items.length };
    },
  });
}

/** A small library that keeps what was saved, published and copied, with the version check of the server. */
export function procedureServer({ item = PUMP_ROUND, definition = FORM, files = [], check = () => [] }: Start = {}) {
  const state = { item, definition, files, versions: item.publishedNumber === null ? [] : VERSIONS };
  const one = `${PROCEDURES}/${item.id}`;
  const guarded = (body: unknown, change: () => Reply): Reply => {
    if ((body as { version: number }).version !== state.item.version) {
      return problem(409, 'version.conflict');
    }

    state.item = { ...state.item, version: state.item.version + 1 };
    return change();
  };
  const draft = () => ({ definition: state.definition, faults: check(state.definition), version: state.item.version });
  const routes: Record<string, Handler | Reply> = {
    [`GET ${PROCEDURES}`]: () => ({ items: [state.item], total: 1 }),
    [`GET ${one}`]: () => state.item,
    [`GET ${one}/draft`]: draft,
    [`PUT ${one}/draft`]: (body) => guarded(body, () => {
      state.definition = (body as Schemas['ProcedureDraftChange']).definition;
      return draft();
    }),
    [`POST ${one}/draft/preview`]: (body) => evaluate(body as Schemas['ProcedurePreview'], state.definition),
    [`GET ${one}/files`]: () => ({ items: state.files, total: state.files.length }),
    [`GET ${one}/versions`]: () => ({ items: state.versions, total: state.versions.length }),
    [`POST ${one}/publish`]: (body) => guarded(body, () => {
      const number = (state.item.publishedNumber ?? 0) + 1;
      state.versions = [{ number, title: state.item.title, description: state.item.description, publishedAt: '2026-12-26T09:00:00Z' }, ...state.versions];
      state.item = { ...state.item, publishedNumber: number };
      return state.item;
    }),
    [`POST ${one}/archive`]: (body) => guarded(body, () => (state.item = { ...state.item, isActive: false })),
    [`POST ${one}/activate`]: (body) => guarded(body, () => (state.item = { ...state.item, isActive: true })),
  };
  for (const { number, title, description, publishedAt } of VERSIONS) {
    routes[`GET ${one}/versions/${number}`] = { versionId: versionIdOf(number), number, title, description, publishedAt, definition, files };
    routes[`POST ${one}/versions/${number}/preview`] = (body) => evaluate(body as Schemas['ProcedurePreview'], definition);
  }

  return {
    routes,
    state,
    /** Somebody else saves the draft. */
    saveElsewhere: (next: Definition) => {
      state.definition = next;
      state.item = { ...state.item, version: state.item.version + 1 };
    },
  };
}

import type { components } from '../src/api/schema';
import { problem, type Handler, type Reply } from './fakeApi';
import { MANUAL, PHOTO } from './files';
import { SITE } from './locations';
import { NORTH } from './people';
import { evaluate, FORM, LEAKS, PRESSURE, PUMP_ROUND } from './procedures';
import { CAN, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type Details = Schemas['InspectionDetails'];
type Item = Schemas['InspectionItem'];
type Evidence = Schemas['InspectionEvidenceItem'];
type AnswerItem = Schemas['InspectionAnswerItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000002${last}`;

export const INSPECTIONS = `/orgs/${NORTH.id}/inspections`;
export const POSITION = id('c1');
export const PICTURES = id('c2');
export const SIGNED = id('c3');
/** The published version that every inspection here asks. */
export const FORM_VERSION = id('f1');
export const EVIDENCE_IDS = [id('e1'), id('e2'), id('e3'), id('e4')];
const NOW = '2027-01-04T09:30:00Z';
const PICTURE_TYPES = ['image/jpeg', 'image/png'];
const LARGEST_BYTES = 26_214_400;

/** The same form, whose pressure is read only after a look at the manual. */
export const withManual = (form: Schemas['ProcedureDefinition']): Schemas['ProcedureDefinition'] => ({
  sections: form.sections.map((section) => ({
    ...section, fields: section.fields.map((field) => (field.id === PRESSURE ? { ...field, documentId: MANUAL.id, mustReview: true } : field)),
  })),
});
/** Above the range that the form expects. */
export const TOO_HIGH: Schemas['ProcedureAnswer'] = { type: 'number', fieldId: PRESSURE, value: 8 };

/** The pump form with a position, photos and a signature. */
export const FULL_FORM: Schemas['ProcedureDefinition'] = {
  sections: [...FORM.sections, {
    id: id('d1'), title: 'Proof', fields: [
      { type: 'place', id: POSITION, phase: 'HandOver', label: 'Where were you?' },
      { type: 'photo', id: PICTURES, phase: 'HandOver', label: 'Photos of the pump', contentTypes: PICTURE_TYPES, largestBytes: LARGEST_BYTES },
      { type: 'signature', id: SIGNED, phase: 'HandOver', label: 'Signature of the technician', isRequired: true, contentTypes: PICTURE_TYPES, largestBytes: LARGEST_BYTES },
    ],
  }],
};

export const OPEN: Item = {
  id: id('a1'), status: 'Open', isLate: false, procedure: { procedureId: PUMP_ROUND.id, number: 2, title: 'Pump round' },
  work: { id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title }, facilityId: SITE.id, path: ['Main site', 'Laboratory'], asset: null,
  assigneeName: CAN.name, dueAt: '2027-01-05T09:00:00Z', timeZone: 'Europe/Istanbul', startedAt: '2027-01-04T09:00:00Z', handedInAt: null,
  score: null, isNonconforming: null, isConforming: null, roundId: null, lastControlOf: null, isCleaningRound: false, isPatrolRound: false, version: 1,
};
/** Stands alone, and nobody has begun it in time. */
export const LATE: Item = { ...OPEN, id: id('a2'), isLate: true, work: null, startedAt: null };
export const FAILED: Item = { ...OPEN, id: id('a3'), status: 'HandedIn', handedInAt: '2027-01-04T10:00:00Z', score: 66.67, isNonconforming: true, isConforming: false };

export const evidence = (index: number, more: Partial<Evidence> = {}): Evidence => ({
  id: EVIDENCE_IDS[index] ?? '', fieldId: PICTURES, version: 1, category: 'Photo', originalId: null, isShown: true, file: PHOTO, note: null,
  createdByName: CAN.name, createdAt: NOW, removedAt: null, signature: null, marks: [], ...more,
});

export const signature = (isCurrent: boolean): Schemas['InspectionSignature'] => ({
  role: 'Technician', declaration: 'I confirm it.', answersVersion: 1, signedAt: NOW, isCurrent,
});

interface Start {
  item?: Item;
  answers?: AnswerItem[];
  pieces?: Evidence[];
  definition?: Schemas['ProcedureDefinition'];
  more?: Partial<Details>;
}

export const answered = (answer: Schemas['ProcedureAnswer'], version = 1, name = CAN.name): AnswerItem => ({
  fieldId: answer.fieldId, version, answer, answeredByName: name, answeredAt: NOW,
});

/** One inspection that keeps what was answered, with the version checks of the server. */
export function inspectionServer({ item = OPEN, answers = [], pieces = [], definition = FULL_FORM, more = {} }: Start = {}) {
  const state = { item, answers, pieces, reviews: [] as Schemas['InspectionReviewItem'][], answersVersion: 1, more: { canStart: false, canAnswer: item.status === 'Open', canCancel: false, ...more } as Partial<Details> };
  const one = `${INSPECTIONS}/${item.id}`;
  const details = (): Details => {
    const given = state.answers.flatMap(({ answer }) => (answer ? [answer] : []));
    const isSigned = state.pieces.some((piece) => piece.fieldId === SIGNED && piece.removedAt === null && piece.signature?.isCurrent);
    const fields = evaluate({ answers: given }, definition).fields.map((field) => (
      field.fieldId === SIGNED ? { ...field, isRequired: true, fault: isSigned ? null : 'Missing' as const } : field
    ));
    return {
      id: item.id, version: state.item.version, item: state.item, answers: state.answers, evidence: state.pieces, reviews: state.reviews, fields,
      result: { score: null, points: 0, highestPoints: 0, failedFieldIds: [], criticalFieldIds: [], isNonconforming: false },
      answersVersion: state.answersVersion, createdByName: CAN.name, createdAt: NOW, handedInByName: null, cancelledAt: null, cancelReason: null,
      canStart: false, canAnswer: false, canCancel: false, ...state.more,
    };
  };
  const change = (next: () => void) => {
    next();
    state.item = { ...state.item, version: state.item.version + 1 };
    return details();
  };
  /** An answer or a file has changed, so nobody has signed what is here now. */
  const endSignatures = () => {
    state.answersVersion += 1;
    state.pieces = state.pieces.map((piece) => (piece.signature ? { ...piece, signature: { ...piece.signature, isCurrent: false } } : piece));
  };
  const answer = (fieldId: string, version: number, given: Schemas['ProcedureAnswer'] | null, name = CAN.name) => change(() => {
    state.answers = [...state.answers.filter((other) => other.fieldId !== fieldId), { fieldId, version: version + 1, answer: given, answeredByName: name, answeredAt: NOW }];
    endSignatures();
  });
  const guarded = (body: unknown, next: () => void): Reply => (
    (body as { version: number }).version === state.item.version ? change(next) : problem(409, 'version.conflict')
  );
  const versionOf = (fieldId: string) => state.answers.find((other) => other.fieldId === fieldId)?.version ?? 0;
  const edit = (piece: string, next: Partial<Evidence>) => {
    state.pieces = state.pieces.map((other) => (other.id === piece ? { ...other, ...next, version: other.version + 1 } : other));
  };
  const routes: Record<string, Handler | Reply> = {
    [`GET ${INSPECTIONS}`]: () => ({ items: [state.item], total: 1 }),
    [`GET ${INSPECTIONS}/procedures`]: () => ({ items: [{ id: PUMP_ROUND.id, code: PUMP_ROUND.code, title: PUMP_ROUND.title, number: 2 }], total: 1 }),
    [`GET ${one}`]: details,
    [`GET /orgs/${NORTH.id}/findings`]: () => ({ items: [], total: 0 }),
    [`GET /orgs/${NORTH.id}/compliance-documents`]: () => ({ items: [], total: 0 }),
    [`GET ${one}/procedure`]: { versionId: FORM_VERSION, number: 2, title: 'Pump round', description: '', publishedAt: '2026-12-01T08:00:00Z', definition, files: [] },
    [`POST ${one}/start`]: (body) => guarded(body, () => {
      state.item = { ...state.item, startedAt: NOW };
      state.more = { ...state.more, canStart: false, canAnswer: true };
    }),
    [`POST ${one}/submit`]: (body) => guarded(body, () => {
      state.item = { ...state.item, status: 'HandedIn', handedInAt: '2027-01-04T10:00:00Z' };
      state.more = { ...state.more, canAnswer: false, canCancel: false };
    }),
    [`POST ${one}/cancel`]: (body) => guarded(body, () => {
      state.item = { ...state.item, status: 'Cancelled' };
      state.more = { ...state.more, canAnswer: false, canCancel: false, cancelledAt: NOW, cancelReason: (body as { reason: string }).reason };
    }),
    [`POST ${one}/evidence`]: (body, _path, query) => change(() => {
      const place = evidence(state.pieces.length);
      state.pieces = [...state.pieces, {
        ...place, fieldId: query?.get('field') ?? '', originalId: query?.get('originalId') ?? null,
        file: { ...PHOTO, id: place.id, name: query?.get('name') ?? '', contentType: (body as { type: string }).type },
      }];
      if (query?.get('field') !== SIGNED) {
        endSignatures();
      }
    }),
  };
  for (const { id: field } of definition.sections.flatMap(({ fields }) => fields)) {
    routes[`PUT ${one}/reviews/${field}`] = (body) => change(() => {
      const { documentId = null, videoId = null } = body as Schemas['InspectionReviewChange'];
      state.reviews = [...state.reviews, { fieldId: field, documentId, videoId, reviewedByName: CAN.name, reviewedAt: NOW, isMine: true }];
    });
    routes[`PUT ${one}/answers/${field}`] = (body) => {
      const { version, answer: given } = body as Schemas['InspectionAnswerChange'];
      return version === versionOf(field) ? answer(field, version, given ?? null) : problem(409, 'version.conflict');
    };
  }

  for (const piece of EVIDENCE_IDS) {
    routes[`PUT ${one}/evidence/${piece}`] = (body) => change(() => {
      const { note, marks } = body as Schemas['InspectionEvidenceNote'];
      edit(piece, { note, ...(marks && { marks }) });
    });
    routes[`DELETE ${one}/evidence/${piece}`] = () => change(() => {
      edit(piece, { removedAt: NOW });
      endSignatures();
    });
    routes[`POST ${one}/evidence/${piece}/sign`] = (body) => {
      const given = body as Schemas['InspectionDeclaration'];
      return given.answersVersion === state.answersVersion
        ? change(() => edit(piece, { signature: { ...given, signedAt: NOW, isCurrent: true } }))
        : problem(409, 'version.conflict');
    };
  }

  return {
    routes,
    state,
    details,
    /** Somebody else answers a question. */
    answerElsewhere: (given: Schemas['ProcedureAnswer'], name = 'Ada Yılmaz') => { answer(given.fieldId, versionOf(given.fieldId), given, name); },
  };
}

export const LEAKING: Schemas['ProcedureAnswer'] = { type: 'boolean', fieldId: LEAKS, value: true };
export const DRY: Schemas['ProcedureAnswer'] = { ...LEAKING, value: false };

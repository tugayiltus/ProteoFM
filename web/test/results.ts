import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { CORRECTED } from './findings';
import { answered, evidence, FAILED, FULL_FORM, INSPECTIONS, inspectionServer, LEAKING, PICTURES, POSITION, signature, SIGNED } from './inspections';
import { BUILDING, SITE } from './locations';
import { NORTH } from './people';
import { CAUSE, LEAKS } from './procedures';
import { CAN } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const RESULT_CODE = '5E'.repeat(32);
export const RESULT_ADDRESS = `https://fm.test/guest/results#code=${RESULT_CODE}`;
export const RESULT = `${INSPECTIONS}/${FAILED.id}/result`;
export const RESULT_LINKS = `${INSPECTIONS}/${FAILED.id}/result-links`;
export const ONE_LINK = `/orgs/${NORTH.id}/result-links`;

const PIECES = [evidence(0, { fieldId: LEAKS, note: 'Below the seal.' }), evidence(1, { fieldId: SIGNED, signature: signature(true) })];
const ANSWERS = [answered(LEAKING), answered({ type: 'text', fieldId: CAUSE, value: 'At the seal' })];

/** The inspection behind the result, with a critical item that failed. */
export const inspected = () => inspectionServer({ item: FAILED, answers: ANSWERS, pieces: PIECES, more: {
  handedInByName: CAN.name,
  result: { score: 66.67, points: 20, highestPoints: 30, failedFieldIds: [LEAKS], criticalFieldIds: [LEAKS], isNonconforming: true },
} });

/** Two optional questions stayed empty, and one does not apply. */
export const SUMMARY: Schemas['InspectionSummary'] = {
  completion: { answered: 12, applicable: 14, percent: 86 },
  unanswered: [
    { fieldId: PICTURES, itemCode: null, label: 'Photos of the pump', isRequired: false, reason: 'PhotoMissing' },
    { fieldId: POSITION, itemCode: null, label: 'Where were you?', isRequired: false, reason: 'LeftEmpty' },
  ],
  notApplicable: [{ fieldId: id('d201'), itemCode: '4.1', label: 'Is the filter clean?', reason: 'The pump has no filter.' }],
};

export const INSPECTION_RESULT: Schemas['InspectionResultPage'] = {
  inspection: inspected().details(), summary: SUMMARY, conformityScore: 66.67, hasCriticalFailure: true,
  findings: [{
    item: CORRECTED.item,
    corrections: CORRECTED.corrections.map(({ rootCause, correction, prevention, correctedAt }) => ({ rootCause, correction, prevention, correctedAt })),
  }],
  solution: 'The seal is new.', durationMinutes: 60, notice: 'inspection.no_safety_decision',
};

export const RESULT_LINK: Schemas['ResultLinkItem'] = {
  id: id('d101'), inspectionId: FAILED.id, recipientName: 'Lena Brandt', recipientEmail: 'lena@customer.test', status: 'Active', createdByName: 'Bora Kaya',
  createdAt: '2027-01-04T11:00:00Z', expiresAt: '2027-01-11T11:00:00Z', revokedAt: null, openings: 2, lastOpenedAt: '2027-01-05T08:00:00Z', version: 4,
};
export const WITHDRAWN_LINK: Schemas['ResultLinkItem'] = {
  ...RESULT_LINK, id: id('d102'), recipientName: 'Marc Petit', recipientEmail: 'marc@customer.test', status: 'Revoked', revokedAt: '2027-01-04T12:00:00Z',
  openings: 0, lastOpenedAt: null,
};
export const OPENINGS: Schemas['ResultLinkOpeningItem'][] = [
  { id: id('d302'), kind: 'Print', openedAt: '2027-01-05T08:00:00Z' },
  { id: id('d301'), kind: 'View', openedAt: '2027-01-05T07:59:00Z' },
];

/** What a recipient without an account reads. */
export const SHARED_RESULT: Schemas['SharedResult'] = {
  heading: { organization: NORTH.name, timeZone: 'Europe/Istanbul', place: [SITE.name, BUILDING.name], asset: null, work: null },
  procedureTitle: FAILED.procedure.title, procedureNumber: FAILED.procedure.number, definition: FULL_FORM,
  answers: ANSWERS.flatMap(({ answer }) => (answer ? [answer] : [])),
  evidence: PIECES.map(({ fieldId, category, note, createdAt, signature: signed }) => ({ fieldId, category, note, createdAt, signature: signed })),
  summary: SUMMARY, conformityScore: 66.67, hasCriticalFailure: true,
  findings: [{ title: 'The guard is loose', severity: 'High', state: 'AwaitingVerification' }],
  handedInByName: CAN.name, handedInAt: FAILED.handedInAt, expiresAt: RESULT_LINK.expiresAt, notice: 'inspection.no_safety_decision',
};

/** Answers for the page of a result, for its links and for the page of a recipient. */
export function onResults(api: FakeApi) {
  return api.on({
    ...inspected().routes,
    [`GET ${RESULT}`]: () => INSPECTION_RESULT,
    [`GET ${RESULT_LINKS}`]: () => ({ items: [RESULT_LINK, WITHDRAWN_LINK], total: 60 }),
    [`GET ${ONE_LINK}/${RESULT_LINK.id}/openings`]: () => ({ items: OPENINGS, total: 60 }),
    'POST /guest/results/open': () => SHARED_RESULT,
  });
}

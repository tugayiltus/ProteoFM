import type { components } from '../src/api/schema';
import type { FindingDetails } from '../src/features/findings/findings';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { BUILDING, SITE } from './locations';
import { NORTH } from './people';
import { CAN, ECE, JOB, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const FINDINGS = `/orgs/${NORTH.id}/findings`;
export const QUEUES = `/orgs/${NORTH.id}/inspection-queues`;
export const DOCUMENTS = `/orgs/${NORTH.id}/compliance-documents`;

/** Work as a finding names it to a person who may open it. */
export const workOf = ({ id: workOrderId, number, title, status, team }: Schemas['WorkOrderDetails']): Schemas['FindingWork'] => ({
  number, status, teamName: team?.name ?? null, details: { workOrderId, title },
});

/** What an inspection found. Nobody corrects it yet. */
export const LEAKING: FindingDetails = {
  id: id('c101'), version: 3, description: 'Oil stands below the pump.', createdByName: 'Bora Kaya', corrections: [], verifications: [],
  item: {
    id: id('c101'), state: 'Open', severity: 'High', isCriticalQuestion: false, isOverdue: true, title: 'The seal leaks', facilityId: SITE.id,
    path: [SITE.name, BUILDING.name], asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false }, inspectionId: id('c201'),
    work: workOf(PUMP_CHECK), correctiveWork: null, responsibleId: null, responsibleName: null,
    dueAt: '2027-01-04T21:30:15Z', timeZone: 'Europe/Istanbul', createdAt: '2026-12-24T09:00:00Z', correctedAt: null, closedAt: null, version: 3,
  },
  measurement: null, canSeeInspection: true, canAssign: true, canCreateOrder: true, canCorrect: false, canVerify: false, canReopen: false,
  isFollowedElsewhere: false, serialNumber: null, needsService: false,
};

/** Corrected for the second time, after the first correction was not enough. */
export const CORRECTED: FindingDetails = {
  ...LEAKING, id: id('c102'), version: 8,
  item: {
    ...LEAKING.item, id: id('c102'), state: 'AwaitingVerification', isOverdue: false, title: 'The guard is loose', responsibleId: CAN.id,
    responsibleName: CAN.name, correctiveWork: workOf(JOB), correctedAt: '2026-12-26T09:00:00Z', version: 8,
  },
  corrections: [
    {
      id: id('c302'), rootCause: 'The thread is worn.', correction: 'New bolts are in.', prevention: 'Check the bolts each month.',
      correctedByName: CAN.name, correctedAt: '2026-12-26T09:00:00Z',
    },
    { id: id('c301'), rootCause: 'A bolt was loose.', correction: 'It is tight.', prevention: null, correctedByName: null, correctedAt: '2026-12-25T09:00:00Z' },
  ],
  verifications: [{
    id: id('c401'), correctionId: id('c301'), outcome: 'Failed', reason: 'It came loose again.', decidedByName: ECE.name, decidedAt: '2026-12-25T12:00:00Z',
  }],
  canAssign: false, canCreateOrder: false, canVerify: true,
};
export const FINDING_LIST = [LEAKING, CORRECTED];

export const FINDING_HISTORY: Schemas['FindingHistoryItem'][] = [
  { id: id('c502'), action: 'finding.assigned', actorName: 'Bora Kaya', occurredAt: '2026-12-24T10:00:00Z', fromName: null, toName: CAN.name },
  { id: id('c501'), action: 'finding.created', actorName: 'Bora Kaya', occurredAt: '2026-12-24T09:00:00Z', fromName: null, toName: null },
];

/** A form that waits for its signature. */
export const UNSIGNED: Schemas['InspectionItem'] = {
  id: id('c202'), status: 'Open', isLate: true, procedure: { procedureId: id('c601'), number: 2, title: 'Pump round' },
  work: { id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title }, facilityId: SITE.id, path: [SITE.name, BUILDING.name],
  asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false }, assigneeName: CAN.name, dueAt: '2027-01-04T21:30:15Z', timeZone: 'Europe/Istanbul',
  startedAt: '2026-12-24T09:00:00Z', handedInAt: null, score: null, isNonconforming: false, isConforming: null, version: 2, roundId: null, lastControlOf: null,
  isCleaningRound: false,
  isPatrolRound: false,
};
export const PROGRAM = { id: id('c701'), name: 'Fire doors', facilityId: SITE.id, facilityName: SITE.name };

/** The record of the first closing. */
export const FIRST_RECORD: Schemas['ComplianceDocumentItem'] = {
  id: id('c801'), source: 'WorkOrder', sourceId: PUMP_CHECK.id, number: 1, previousId: null, approvedAt: '2026-12-24T12:00:00Z', approvedByName: 'Bora Kaya',
  size: 48_000, storedAt: '2026-12-24T12:01:00Z', canOpen: true, canRetry: false,
};
/** The record after the work was opened again and closed once more. */
export const SECOND_RECORD: Schemas['ComplianceDocumentItem'] = {
  ...FIRST_RECORD, id: id('c802'), number: 2, previousId: FIRST_RECORD.id, approvedAt: '2026-12-26T12:00:00Z', storedAt: '2026-12-26T12:01:00Z',
};
export const RECORDS = [SECOND_RECORD, FIRST_RECORD];

/** Work of another team that has to be ready first. */
export const MECHANIC: Schemas['LinkedWork'] = {
  number: JOB.number, status: 'Open', teamName: 'Night shift',
  details: {
    workOrderId: JOB.id, title: JOB.title, assigneeName: null, dueAt: '2027-01-04T21:30:15Z', isRequired: true, diagnosis: 'The shaft is bent.',
    reason: 'The motor cannot turn.', linkedAt: '2026-12-24T10:00:00Z',
  },
};
/** Work of another team that the person may not open. */
export const CLOSED_OFF: Schemas['LinkedWork'] = { number: '2026-00031', status: 'InProgress', teamName: 'Night shift', details: null };

/** Answers for the pages of findings and for what the page of a work order shows of them. */
export function onFindings(api: FakeApi) {
  api.on({
    [`GET ${FINDINGS}`]: () => ({ items: FINDING_LIST.map(({ item }) => item), total: 60 }),
    [`GET ${QUEUES}/WaitingSignature`]: () => ({ items: [UNSIGNED], total: 60 }),
    [`GET ${QUEUES}/MissingEvidence`]: () => ({ items: [], total: 0 }),
    [`GET /orgs/${NORTH.id}/inspection-programs`]: () => ({ items: [PROGRAM], total: 1 }),
    [`GET /orgs/${NORTH.id}/finding-rule`]: () => ({ automaticWork: 'CriticalOnly', version: 2 }),
    [`GET ${DOCUMENTS}`]: () => ({ items: RECORDS, total: RECORDS.length }),
    [`GET /orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/dependents`]: () => ({
      workOrderId: PUMP_CHECK.id, version: PUMP_CHECK.version, main: null, dependents: [MECHANIC, CLOSED_OFF], canAdd: true, canLink: true,
    }),
  });
  for (const finding of FINDING_LIST) {
    api.on({
      [`GET ${FINDINGS}/${finding.id}`]: () => finding,
      [`GET ${FINDINGS}/${finding.id}/history`]: () => ({ items: FINDING_HISTORY, total: 60 }),
    });
  }
  return api;
}

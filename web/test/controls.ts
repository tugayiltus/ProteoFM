import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { LEAKING as LEAKING_SEAL } from './findings';
import { FAILED as FAILED_INSPECTION, OPEN as OPEN_INSPECTION } from './inspections';
import { SITE } from './locations';
import { BORA } from './members';
import { NORTH } from './people';
import { PUMP_ROUND } from './procedures';
import { CAN, JOB, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type ControlPlanItem = Schemas['ControlPlanItem'];
type ControlRecordItem = Schemas['ControlRecordItem'];
type CertificateItem = Schemas['CertificateItem'];
type CalibrationItem = Schemas['CalibrationItem'];
type LastControlItem = Schemas['LastControlItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

const ORG = `/orgs/${NORTH.id}`;
export const CONTROLS = `${ORG}/controls`;
export const CERTIFICATES = `${ORG}/certificates`;
export const CALIBRATIONS = `${ORG}/calibrations`;
export const LAST_CONTROLS = `${ORG}/last-controls`;
export const lastControlsOf = (workOrderId: string) => `GET ${ORG}/work-orders/${workOrderId}/last-controls`;

const ASSET = { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false };

/** A member inspects it, and its day has passed. */
export const YEARLY: ControlPlanItem = {
  id: id('d101'), version: 3, asset: ASSET, facilityId: SITE.id, title: 'Yearly pressure test', type: 'LegalInspection',
  inspector: { id: BORA.id, name: BORA.displayName, isActive: true }, outsideBody: null, standard: 'Pressure equipment rules', unit: 'Month', every: 12,
  nextDueOn: '2027-01-02', reminderDays: 14, state: 'Overdue', lastPerformedOn: '2026-01-02', lastOutcome: 'Passed',
};
/** An outside body inspects it, and nobody has done so yet. */
export const OUTSIDE: ControlPlanItem = {
  ...YEARLY, id: id('d102'), version: 1, title: 'Lift inspection', type: 'SafetyTest', inspector: null, outsideBody: 'Nordic Inspection', standard: null, every: 6,
  nextDueOn: '2027-05-01', state: 'Planned', lastPerformedOn: null, lastOutcome: null,
};
export const RESTING: ControlPlanItem = { ...YEARLY, id: id('d103'), title: 'Old valve test', state: 'Inactive' };

export const FAILED_RECORD: ControlRecordItem = {
  id: id('d111'), dueOn: '2027-01-02', performedOn: '2027-01-03', outcome: 'Failed', inspector: { id: BORA.id, name: BORA.displayName, isActive: true },
  outsideBody: null, note: 'The valve opens too late.', recordedBy: BORA.displayName, recordedAt: '2027-01-03T10:00:00Z',
};
export const PASSED_RECORD: ControlRecordItem = {
  ...FAILED_RECORD, id: id('d112'), dueOn: '2026-01-02', performedOn: '2026-01-02', outcome: 'Passed', note: null, recordedBy: null, recordedAt: '2026-01-02T10:00:00Z',
};

/** Its second version waits for its document. The first one has it, and it has ended. */
export const VESSEL: CertificateItem = {
  id: id('d201'), version: 2, asset: ASSET, facilityId: SITE.id, name: 'Pressure vessel certificate', state: 'Valid', validUntil: '2027-02-01',
  versions: [
    {
      id: id('d212'), number: 2, documentNumber: 'PV-2026-7', issuer: 'Nordic Inspection', validFrom: '2026-02-01', validUntil: '2027-02-01', state: 'Valid',
      file: null, createdBy: 'Ada Yılmaz', createdAt: '2026-02-01T09:00:00Z',
    },
    {
      id: id('d211'), number: 1, documentNumber: 'PV-2025-3', issuer: 'Nordic Inspection', validFrom: '2025-02-01', validUntil: '2026-02-01', state: 'Ended',
      file: { id: id('d221'), name: 'vessel-2025.pdf', contentType: 'application/pdf', scanState: 'Clean' }, createdBy: null, createdAt: '2025-02-01T09:00:00Z',
    },
  ],
};

/** The server has compared it. It stands exactly on the edge of the tolerance. */
export const INSIDE: CalibrationItem = {
  id: id('d301'), asset: ASSET, facilityId: SITE.id, name: 'Outlet pressure', referenceValue: 6, tolerance: 0.25, measuredValue: 6.25, unit: 'bar',
  isWithinTolerance: true, measuredAt: '2027-01-04T08:00:00Z', note: null, findingId: null, createdBy: CAN.name, createdAt: '2027-01-04T08:05:00Z',
};
export const BEYOND: CalibrationItem = {
  ...INSIDE, id: id('d302'), name: 'Inlet pressure', measuredValue: 6.2501, isWithinTolerance: false, note: 'After the storm', findingId: LEAKING_SEAL.id, createdBy: null,
};

const FIRST_FORM = { procedureId: PUMP_ROUND.id, number: 2, title: 'Pump round' };
/** The work is finished, and nobody has the control yet. */
export const WAITING: LastControlItem = {
  id: id('d401'), state: 'Open', work: { id: JOB.id, number: JOB.number, title: JOB.title }, facilityId: SITE.id, procedure: FIRST_FORM,
  finishedAt: '2027-01-04T08:00:00Z', previousId: null, inspection: null, findings: [], cancelledAt: null, cancelReason: null, createdAt: '2027-01-04T08:00:00Z',
  canAssign: true, version: 1,
};
/** The control of the pump failed. What was corrected is controlled again. */
export const FAILED_CONTROL: LastControlItem = {
  ...WAITING, id: id('d402'), state: 'Failed', work: { id: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title }, canAssign: false,
  inspection: { ...FAILED_INSPECTION, assigneeName: 'Ece Arslan' },
  findings: [{
    id: LEAKING_SEAL.id, title: 'The seal leaks', state: 'Closed', correctiveWork: { id: JOB.id, number: JOB.number, title: JOB.title },
    corrections: [{
      id: id('d411'), rootCause: 'The seal was old', correction: 'New seal', prevention: 'Change it each year', correctedByName: CAN.name,
      correctedAt: '2027-01-04T12:00:00Z',
    }],
  }],
};
export const REPEATED_CONTROL: LastControlItem = {
  ...FAILED_CONTROL, id: id('d403'), state: 'Open', previousId: FAILED_CONTROL.id, inspection: { ...OPEN_INSPECTION, assigneeName: null }, findings: [],
};
export const CANCELLED_CONTROL: LastControlItem = {
  ...FAILED_CONTROL, id: id('d404'), state: 'Cancelled', inspection: null, findings: [], cancelledAt: '2027-01-05T08:00:00Z', cancelReason: 'The work was opened again',
};

const listOf = (items: object[]) => () => ({ items, total: 60 });

/** Answers for the pages of controls and for what an asset and a work order show of them. */
export function onControls(api: FakeApi) {
  api.on({
    [`GET ${CONTROLS}`]: listOf([YEARLY, OUTSIDE, RESTING]),
    [`GET ${CERTIFICATES}`]: listOf([VESSEL]),
    [`GET ${CERTIFICATES}/expiring`]: listOf([VESSEL]),
    [`GET ${CERTIFICATES}/${VESSEL.id}`]: () => VESSEL,
    [`GET ${CALIBRATIONS}`]: listOf([INSIDE, BEYOND]),
    [`GET ${LAST_CONTROLS}`]: listOf([WAITING, REPEATED_CONTROL]),
    [lastControlsOf(PUMP_CHECK.id)]: () => [FAILED_CONTROL, REPEATED_CONTROL, CANCELLED_CONTROL],
  });
  for (const plan of [YEARLY, OUTSIDE, RESTING]) {
    api.on({
      [`GET ${CONTROLS}/${plan.id}`]: () => plan,
      [`GET ${CONTROLS}/${plan.id}/records`]: listOf([FAILED_RECORD, PASSED_RECORD]),
    });
  }
  return api;
}

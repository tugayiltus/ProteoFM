import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { problem, type FakeApi } from './fakeApi';
import { MANUAL } from './files';
import { BUILDING, SITE } from './locations';
import { SMALL_SEAL } from './parts';
import { account, NORTH } from './people';
import { WATER } from './workCatalog';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
export const page = <T>(items: T[], total = items.length) => ({ items, total });

export const VENDORS = `/orgs/${NORTH.id}/vendors`;
export const JOBS_OF_WORK = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}/vendor-jobs`;
export const VENDOR_JOBS = `/orgs/${NORTH.id}/vendor-jobs`;
export const PORTAL = `/orgs/${NORTH.id}/vendor-portal/jobs`;

/** A vendor with everything that its page can show. */
export const PUMP_CARE: Schemas['VendorDetails'] = {
  id: id('f101'), kind: 'Service', name: 'Pump Care', externalCode: 'V-100', serviceArea: 'The north of the city', website: 'https://pumpcare.test',
  address: '4 Harbour Street', contactName: 'Mia Lang', contactEmail: 'office@pumpcare.test', contactPhone: '+49 30 5550100', isActive: true,
  sites: [{ id: SITE.id, name: SITE.name }], categories: [{ id: WATER.id, name: WATER.name }],
  parts: [{ id: SMALL_SEAL.id, name: SMALL_SEAL.name }], assets: [{ id: BOOSTER.id, name: BOOSTER.name }], canEdit: true, version: 3,
};
/** A second vendor at the same site. */
export const FLOW_WORKS: Schemas['VendorDetails'] = {
  ...PUMP_CARE, id: id('f102'), name: 'Flow Works', externalCode: null, serviceArea: null, website: null, address: null, contactName: null, contactEmail: null,
  contactPhone: null, categories: [], parts: [], assets: [], isActive: false, version: 1,
};

/** The paper is over, and the contract holds for a long time. */
export const PUMP_CARE_LINE: Schemas['VendorItem'] = {
  id: PUMP_CARE.id, kind: PUMP_CARE.kind, name: PUMP_CARE.name, externalCode: PUMP_CARE.externalCode, isActive: true, nextDocumentEnd: '2026-01-31',
  contractEndsOn: '2099-12-31', version: 3,
};
export const FLOW_WORKS_LINE: Schemas['VendorItem'] = {
  ...PUMP_CARE_LINE, id: FLOW_WORKS.id, name: FLOW_WORKS.name, externalCode: null, isActive: false, nextDocumentEnd: null, contractEndsOn: null, version: 1,
};

export const INSURANCE: Schemas['VendorDocumentItem'] = {
  id: id('f201'), kind: 'Insurance', name: 'Liability insurance', validUntil: '2026-01-31', noticeDays: 30, isExpired: true, file: MANUAL, version: 2,
};
export const CERTIFICATE: Schemas['VendorDocumentItem'] = {
  id: id('f202'), kind: 'Certificate', name: 'Welding certificate', validUntil: null, noticeDays: 30, isExpired: false, file: null, version: 1,
};

export const YEARLY: Schemas['VendorContractItem'] = {
  id: id('f301'), name: 'Pump service', number: 'C-7', startsOn: '2026-01-01', endsOn: '2099-12-31', responseMinutes: 240, serviceMinutes: 1440, noticeDays: 30,
  endedAt: null, endReason: null, isOpen: true, version: 2,
};
export const OLD_CONTRACT: Schemas['VendorContractItem'] = {
  ...YEARLY, id: id('f302'), name: 'Trial service', number: null, endedAt: '2026-06-01T09:00:00Z', endReason: 'Too slow', isOpen: false, version: 3,
};

/** The job of the vendor. The note stays inside. */
export const SUBMITTED: Schemas['VendorJobItem'] = {
  id: id('f401'), workOrderId: PUMP_CHECK.id, vendor: { id: PUMP_CARE.id, name: PUMP_CARE.name }, contractId: YEARLY.id, status: 'Submitted',
  instructions: 'Change the seal of the pump.', internalNote: 'Check the bill twice.', dispatchedAt: '2027-01-04T06:00:00Z', responseDueAt: '2027-01-04T10:00:00Z',
  serviceDueAt: '2027-01-05T06:00:00Z', respondedAt: '2027-01-04T07:00:00Z', plannedArrivalAt: '2027-01-04T11:00:00Z', submittedAt: '2027-01-04T13:00:00Z',
  returnReason: null, closedAt: null, closeReason: null,
  updates: [{
    id: id('f411'), kind: 'Submitted', source: 'Portal', text: 'The seal is new.', plannedArrivalAt: null, recordedByName: 'Leo Brandt', recordedAt: '2027-01-04T13:00:00Z',
  }],
  files: [], rating: null, version: 5,
};
export const COMPLETED: Schemas['VendorJobItem'] = { ...SUBMITTED, status: 'Completed', closedAt: '2027-01-04T14:00:00Z', version: 6 };

export const LEO: Schemas['VendorAccessItem'] = {
  id: id('f501'), email: 'leo@pumpcare.test', name: 'Leo Brandt', state: 'Active', validUntil: '2027-03-01T20:59:30Z', jobIds: [SUBMITTED.id],
  opensOrders: false, version: 2,
};
export const INVITED_PERSON: Schemas['VendorAccessItem'] = {
  id: id('f502'), email: 'kim@pumpcare.test', name: null, state: 'Invited', validUntil: '2027-03-01T20:59:00Z', jobIds: [SUBMITTED.id],
  opensOrders: false, version: 1,
};

export const OVERVIEW: Schemas['VendorOverview'] = {
  openJobs: 1, completedJobs: 4, response: { met: 3, measured: 4 }, service: { met: 0, measured: 0 }, averageScore: 4.5, ratings: 2, spending: [],
};
export const JOB_LINE: Schemas['VendorJobSummary'] = {
  id: SUBMITTED.id, workOrderId: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title, facilityName: SITE.name, status: 'Submitted',
  dispatchedAt: SUBMITTED.dispatchedAt, serviceDueAt: SUBMITTED.serviceDueAt, closedAt: null, score: null,
};

/** What the person of the vendor gets of the job, and nothing more. */
export const OFFERED: Schemas['VendorPortalJob'] = {
  id: SUBMITTED.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title, instructions: SUBMITTED.instructions, status: 'Offered', place: [SITE.name, BUILDING.name],
  assetName: BOOSTER.name, dispatchedAt: SUBMITTED.dispatchedAt, responseDueAt: SUBMITTED.responseDueAt, serviceDueAt: SUBMITTED.serviceDueAt,
  plannedArrivalAt: null, submittedAt: null, returnReason: null, updates: [],
  files: [{ id: MANUAL.id, name: 'plan.pdf', contentType: 'application/pdf', size: 1200, isOwn: false, scanState: 'Clean', addedAt: '2027-01-04T06:00:00Z' }], version: 1,
};
/** A job that came back, with everything that its page can show. */
export const RETURNED: Schemas['VendorPortalJob'] = {
  ...OFFERED, status: 'InProgress', plannedArrivalAt: SUBMITTED.plannedArrivalAt, submittedAt: SUBMITTED.submittedAt, returnReason: 'It still leaks.',
  updates: [
    { id: id('f411'), kind: 'Submitted', text: 'The seal is new.', plannedArrivalAt: null, recordedAt: '2027-01-04T13:00:00Z' },
    { id: id('f412'), kind: 'ArrivalPlanned', text: null, plannedArrivalAt: '2027-01-04T11:00:00Z', recordedAt: '2027-01-04T07:00:00Z' },
  ],
  files: [
    ...OFFERED.files,
    { id: id('f421'), name: 'seal.png', contentType: 'image/png', size: 2400, isOwn: true, scanState: 'Waiting', addedAt: '2027-01-04T12:50:00Z' },
  ],
  version: 6,
};
/** The job of the other vendor at the same site. */
export const OTHER_OFFER: Schemas['VendorPortalJob'] = {
  ...OFFERED, id: id('f402'), number: '2026-00031', title: 'Clean the drains', instructions: 'Start at the gate.', assetName: null, files: [],
};
export const portalLine = ({ id: jobId, number, title, status, place, dispatchedAt, serviceDueAt }: Schemas['VendorPortalJob']) => (
  { id: jobId, number, title, status, place, dispatchedAt, serviceDueAt }
);

/** Somebody from outside. The membership has no role, only the vendor. */
export const personOf = (vendor: Schemas['VendorDetails']) => {
  const person = account({ vendorId: vendor.id });
  return { ...person, user: { ...person.user, displayName: 'Leo Brandt', email: 'leo@pumpcare.test' } };
};

export const PORTAL_ORDERS = `/orgs/${NORTH.id}/vendor-portal/orders`;
/** An order as it goes out: no request, no approval and nobody from inside. */
export const SENT_ORDER: Schemas['PortalOrder'] = {
  id: id('c501'), number: 'PO-000007', state: 'Sent', orderVersion: 2, deliveryAddress: 'Dock Street 1', invoiceAddress: 'Office Road 2',
  note: 'Deliver to the gate.', totals: { currency: 'TRY', net: 850.5, tax: 170.1, gross: 1020.6 }, sentAt: '2026-12-27T07:00:00Z',
  lines: [{
    vendorCode: 'PC-25', sku: 'SEAL-25', partName: 'Shaft seal', unit: 'Piece', quantity: 10, received: 0,
    price: { packSize: 10, packPrice: 850.5, discountPercent: 0, taxPercent: 20, carriage: 0, deliveryDays: 3, vendorCode: 'PC-25' },
    net: 850.5, tax: 170.1, gross: 1020.6,
  }],
  updates: [], version: 11,
};

export function onVendors(api: FakeApi) {
  api.on({ [`GET ${VENDORS}`]: () => page([PUMP_CARE_LINE, FLOW_WORKS_LINE], 60) });
  for (const vendor of [PUMP_CARE, FLOW_WORKS]) {
    const isFirst = vendor === PUMP_CARE;
    api.on({
      [`GET ${VENDORS}/${vendor.id}`]: () => vendor,
      [`GET ${VENDORS}/${vendor.id}/overview`]: () => OVERVIEW,
      [`GET ${VENDORS}/${vendor.id}/jobs`]: () => page(isFirst ? [JOB_LINE] : []),
      [`GET ${VENDORS}/${vendor.id}/documents`]: () => page(isFirst ? [INSURANCE, CERTIFICATE] : []),
      [`GET ${VENDORS}/${vendor.id}/contracts`]: () => page(isFirst ? [YEARLY, OLD_CONTRACT] : []),
      [`GET ${VENDORS}/${vendor.id}/accesses`]: () => page(isFirst ? [LEO, INVITED_PERSON] : []),
    });
  }
  return api;
}

/** The portal as one person of a vendor gets it. The job of anybody else does not exist there. */
export function onPortal(api: FakeApi, vendor: Schemas['VendorDetails'], jobs: Schemas['VendorPortalJob'][]) {
  api.on({
    'GET /me': personOf(vendor),
    [`GET ${PORTAL}`]: () => page(jobs.map(portalLine)),
    [`GET ${PORTAL_ORDERS}`]: () => page([SENT_ORDER]),
    [`GET ${PORTAL_ORDERS}/${SENT_ORDER.id}`]: () => SENT_ORDER,
    [`GET ${PORTAL}/${OFFERED.id}`]: () => problem(404, 'not_found'),
    [`GET ${PORTAL}/${OTHER_OFFER.id}`]: () => problem(404, 'not_found'),
  });
  for (const job of jobs) {
    api.on({ [`GET ${PORTAL}/${job.id}`]: () => job });
  }
  return api;
}

import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';
import { ELECTRIC } from './teams';
import { CAN, DRIP, ECE, PUMP_CHECK, sideRoutes, workItem } from './workOrders';
import { NIGHT_LOAD, WEDNESDAY_LOAD } from './workforce';

type Schemas = components['schemas'];
type VisitItem = Schemas['VisitItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const ORG = `/orgs/${NORTH.id}`;

export const CALLS = `${ORG}/service-calls`;
export const VISITS = `${ORG}/visits`;
export const FIELD_DAY = `${ORG}/field-day`;

/** An invented number of a range that is kept free for stories. */
export const CALLER_PHONE = '+442079460000';
const FAULT = { latitude: 41.01224, longitude: 28.97602 };

/** Somebody called about the pump. The target passed two hours and ten minutes ago. */
export const PHONE_CALL: Schemas['ServiceCallItem'] = {
  work: workItem(PUMP_CHECK), workType: PUMP_CHECK.workType, source: 'Phone', openedByName: 'Ada Yılmaz', callerName: 'Gül Acar',
  callerDepartment: ELECTRIC.name, documentNumber: 'F-114', hasPhone: true, lateMinutes: 130,
};
/** A request of the portal has no caller. */
export const PORTAL_CALL: Schemas['ServiceCallItem'] = {
  work: workItem(DRIP), workType: DRIP.workType, source: 'Portal', openedByName: 'Bora Kaya', callerName: null,
  callerDepartment: null, documentNumber: null, hasPhone: false, lateMinutes: null,
};
export const PUMP_CALL: Schemas['ServiceCallDetails'] = {
  work: PUMP_CHECK, source: 'Phone', canHold: true, canContinue: false,
  call: {
    channel: 'Phone', callerName: 'Gül Acar', callerPhone: CALLER_PHONE, hasPhone: true, department: { id: ELECTRIC.id, name: ELECTRIC.name },
    documentNumber: 'F-114', placeNote: 'The gate behind the canteen', point: FAULT,
  },
};

/** The signed-in person goes to the pump on Wednesday from 9:00 to 9:45. */
export const MY_VISIT: VisitItem = {
  id: id('e901'), work: { work: workItem(PUMP_CHECK), placeNote: 'The gate behind the canteen', point: FAULT }, membershipId: id('00a1'), personName: 'Ada Yılmaz',
  plannedStartAt: '2027-01-20T06:00:00Z', plannedEndAt: '2027-01-20T06:45:00Z', state: 'Planned', arrivedAt: null, finishedAt: null, minutes: null, note: null,
  closedAt: null, closedByName: null, closing: null, closeReason: null, keptPositions: [], isMine: true, bookingId: id('e911'), bookingVersion: 1, version: 3,
};
export const MY_BEGUN_VISIT: VisitItem = { ...MY_VISIT, state: 'Arrived', arrivedAt: '2027-01-20T06:05:00Z', version: 4 };
export const MY_FINISHED_VISIT: VisitItem = {
  ...MY_BEGUN_VISIT, state: 'Finished', finishedAt: '2027-01-20T06:55:00Z', minutes: 50, note: 'The seal is new.', version: 5,
};
/** Can is at the pump, and has not finished. */
export const CAN_ON_SITE: VisitItem = {
  ...MY_BEGUN_VISIT, id: id('e902'), membershipId: CAN.id, personName: CAN.name, keptPositions: null, isMine: false, bookingId: id('e912'),
};
/** The person of this visit may not see the work any more. */
export const HIDDEN_VISIT: VisitItem = {
  ...MY_BEGUN_VISIT, id: id('e903'), work: null, state: 'Closed', closedAt: '2027-01-20T07:00:00Z', closing: 'AccessLost', bookingId: id('e913'),
};

/** Can gave his place three hours and five minutes before the day was read. Ece never gave one. */
export const DAY: Schemas['FieldDay'] = {
  timeZone: 'Europe/Istanbul', on: '2027-01-20', readAt: '2027-01-20T09:10:00Z', mapProvider: 'None', total: 2, visits: [CAN_ON_SITE],
  people: [
    {
      id: CAN.id, name: CAN.name, shifts: [WEDNESDAY_LOAD], absences: [], isWorking: true, workingOn: workItem(PUMP_CHECK), workingSince: '2027-01-20T06:10:00Z',
      lastPosition: { point: { latitude: 41.0131, longitude: 28.9755 }, accuracyMeters: 12, step: 'Arrive', measuredAt: '2027-01-20T06:05:00Z', ageMinutes: 185 },
    },
    {
      id: ECE.id, name: ECE.name, shifts: [NIGHT_LOAD], absences: [], isWorking: false, workingOn: null, workingSince: null, lastPosition: null,
    },
  ],
};

export const CANDIDATES: Schemas['VisitCandidate'][] = [
  {
    membershipId: CAN.id, name: CAN.name, earliestStart: '2027-01-20T07:00:00Z', bookedMinutes: 45, distanceKilometers: 1.4, positionAgeMinutes: 185,
    positionSource: 'Arrive', positionAt: '2027-01-20T06:05:00Z',
  },
  {
    membershipId: ECE.id, name: ECE.name, earliestStart: '2027-01-20T19:00:00Z', bookedMinutes: 60, distanceKilometers: null, positionAgeMinutes: null,
    positionSource: null, positionAt: null,
  },
];

/** Answers for calls and visits. People, shifts and open work come from `onWorkforce`. */
export function onFieldService(api: FakeApi): FakeApi {
  const work = `${ORG}/work-orders/${PUMP_CHECK.id}`;
  return api.on({
    [`GET ${CALLS}`]: () => ({ items: [PHONE_CALL, PORTAL_CALL], total: 60 }),
    [`GET ${CALLS}/${PUMP_CHECK.id}`]: () => PUMP_CALL,
    ...sideRoutes(work),
    [`GET ${work}/visits`]: () => [CAN_ON_SITE],
    [`GET ${work}/visit-candidates`]: () => CANDIDATES,
    [`GET ${VISITS}/mine`]: (_body, _path, query) => (
      query?.get('view') === 'Past' ? { items: [MY_FINISHED_VISIT, HIDDEN_VISIT], total: 2 } : { items: [MY_VISIT], total: 1 }
    ),
    ...Object.fromEntries([MY_VISIT, CAN_ON_SITE, HIDDEN_VISIT].map((visit) => [`GET ${VISITS}/${visit.id}`, () => visit])),
    [`GET ${FIELD_DAY}`]: () => DAY,
  });
}

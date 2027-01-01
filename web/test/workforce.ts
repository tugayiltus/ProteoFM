import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { BUILDING, OTHER_SITE, SITE } from './locations';
import { NORTH } from './people';
import { INSPECTION } from './workCatalog';
import { CAN, ECE, JOB, PUMP_CHECK, workItem } from './workOrders';

type Schemas = components['schemas'];
type Person = Schemas['PersonCapacity'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;
const ORG = `/orgs/${NORTH.id}`;
const ZONE = 'Europe/Istanbul';

export const CAPACITY = `${ORG}/work-schedule/capacity`;
export const POOL = `${ORG}/work-schedule/pool`;
export const BOOKINGS = `${ORG}/bookings`;
export const DISPATCH = `${ORG}/dispatch`;
export const PEOPLE = `${ORG}/workforce`;
export const SHIFTS = `${ORG}/shifts`;
export const SKILLS = `${ORG}/skills`;
export const POLICY = `${ORG}/assignment-policies/${SITE.id}`;

export const ELECTRICAL: Schemas['SkillItem'] = { id: id('f101'), name: 'Electrical work', workTypeIds: [INSPECTION.id], isActive: true, version: 2, needsQualification: true };
export const FORKLIFT: Schemas['SkillItem'] = { id: id('f102'), name: 'Forklift', workTypeIds: [], isActive: false, version: 1, needsQualification: false };

export const DAY_SHIFT: Schemas['ShiftItem'] = {
  id: id('f201'), facilityId: SITE.id, name: 'Day', startMinute: 480, endMinute: 1020, weekdays: [1, 2, 3, 4, 5], members: [CAN], isActive: true, version: 3,
};
/** It starts in the evening and ends on the next morning. */
export const NIGHT_SHIFT: Schemas['ShiftItem'] = {
  id: id('f202'), facilityId: SITE.id, name: 'Night', startMinute: 1320, endMinute: 360, weekdays: [3], members: [ECE], isActive: true, version: 5,
};

export const ABSENCE: Schemas['AbsenceItem'] = { id: id('f301'), startsAt: '2027-01-22T05:00:00Z', endsAt: '2027-01-22T14:00:00Z', isOutside: false };
export const CAN_AT_WORK: Schemas['WorkforcePerson'] = {
  id: CAN.id, name: CAN.name, skillIds: [ELECTRICAL.id], workTypeIds: [], absences: [ABSENCE], version: 4,
};
export const ECE_AT_WORK: Schemas['WorkforcePerson'] = { id: ECE.id, name: ECE.name, skillIds: [], workTypeIds: [INSPECTION.id], absences: [], version: 1 };

const dayLoad = (on: string, bookedMinutes: number): Schemas['ShiftLoad'] => ({
  shiftId: DAY_SHIFT.id, shiftName: DAY_SHIFT.name, on, startsAt: `${on}T05:00:00Z`, endsAt: `${on}T14:00:00Z`,
  minutes: 540, bookedMinutes, leftMinutes: 540 - bookedMinutes,
});
export const WEDNESDAY_LOAD = dayLoad('2027-01-20', 45);
export const THURSDAY_LOAD = dayLoad('2027-01-21', 600);
export const NIGHT_LOAD: Schemas['ShiftLoad'] = {
  shiftId: NIGHT_SHIFT.id, shiftName: NIGHT_SHIFT.name, on: '2027-01-20', startsAt: '2027-01-20T19:00:00Z', endsAt: '2027-01-21T03:00:00Z',
  minutes: 480, bookedMinutes: 60, leftMinutes: 420,
};

const { number, title, status, priority, facilityId, version } = PUMP_CHECK;
/** Can checks the pump on Wednesday from 9:00 to 9:45. */
export const PUMP_BOOKING: Schemas['CapacityBooking'] & { work: Schemas['CapacityWork'] } = {
  id: id('f401'), startsAt: '2027-01-20T06:00:00Z', endsAt: '2027-01-20T06:45:00Z', shiftId: DAY_SHIFT.id, shiftOn: '2027-01-20', isAutomatic: false, version: 7,
  work: { id: PUMP_CHECK.id, number, title, status, priority, facilityId, version },
};
/** Ece has work after midnight, on the clock of Thursday, in the shift of Wednesday. */
export const NIGHT_BOOKING: typeof PUMP_BOOKING = {
  id: id('f402'), startsAt: '2027-01-20T22:30:00Z', endsAt: '2027-01-20T23:30:00Z', shiftId: NIGHT_SHIFT.id, shiftOn: '2027-01-20', isAutomatic: true, version: 2,
  work: { id: id('f502'), number: '2026-00031', title: 'Check the doors', status: 'InProgress', priority: 'Medium', facilityId: SITE.id, version: 3 },
};
/** Work that the planner may not see. Its time is still taken. */
export const HIDDEN_BOOKING: Schemas['CapacityBooking'] = {
  id: id('f403'), startsAt: '2027-01-21T05:00:00Z', endsAt: '2027-01-21T15:00:00Z', shiftId: DAY_SHIFT.id, shiftOn: '2027-01-21', isAutomatic: false, version: 1, work: null,
};

/** Can also worked on something that nobody had planned, and paused after half an hour. */
export const UNPLANNED: Schemas['WorkedTime'] = {
  id: id('f411'), startedAt: '2027-01-20T06:15:00Z', endedAt: '2027-01-20T06:45:00Z',
  work: { id: JOB.id, number: JOB.number, title: JOB.title, status: 'OnHold', priority: JOB.priority, facilityId: JOB.facilityId, version: JOB.version },
};
/** Work that the planner may not see and that still goes on. */
export const HIDDEN_WORKED: Schemas['WorkedTime'] = { id: id('f412'), startedAt: '2027-01-21T05:30:00Z', endedAt: null, work: null };

export const CAN_LOAD: Person = {
  id: CAN.id, name: CAN.name, shifts: [WEDNESDAY_LOAD, THURSDAY_LOAD, dayLoad('2027-01-22', 0)], absences: [ABSENCE], bookings: [PUMP_BOOKING, HIDDEN_BOOKING], worked: [UNPLANNED, HIDDEN_WORKED],
};
export const ECE_LOAD: Person = { id: ECE.id, name: ECE.name, shifts: [NIGHT_LOAD], absences: [], bookings: [NIGHT_BOOKING], worked: [] };

const poolItem = (last: string, name: string, more: Partial<Schemas['PoolItem']>): Schemas['PoolItem'] => ({
  work: { ...workItem(PUMP_CHECK), id: id(last), number: `2026-000${last.slice(-2)}`, title: name, assigneeName: null, dueAt: null, version: 6 },
  workTypeId: INSPECTION.id, assigneeId: null, estimateMinutes: 30, skills: [], checkCode: null, ...more,
});
export const LAMP = poolItem('f541', 'Change the lamp', { skills: [ELECTRICAL.name], estimateMinutes: 60 });
export const FILTER = poolItem('f542', 'Clean the filter', {});
/** The assistant looked for a person and found nobody. */
export const LIFT = poolItem('f543', 'Repair the lift', { checkCode: 'schedule.no_time', estimateMinutes: 300 });
export const OPEN_WORK = [LAMP, FILTER, LIFT];

export const PREVIEW: Schemas['BookingPreview'] = {
  refusal: null, startsAt: '2027-01-20T22:00:00Z', endsAt: '2027-01-20T22:45:00Z', source: WEDNESDAY_LOAD, sourceAfter: dayLoad('2027-01-20', 0),
  target: NIGHT_LOAD, targetAfter: { ...NIGHT_LOAD, bookedMinutes: 105, leftMinutes: 375 },
};

const proposal = ({ work, skills }: Schemas['PoolItem'], startsAt: string, minutes: number): Schemas['DispatchProposal'] => ({
  workOrderId: work.id, version: work.version, number: work.number, title: work.title, refusal: null, person: CAN, startsAt, minutes, bookedMinutes: 645,
  before: WEDNESDAY_LOAD, after: dayLoad('2027-01-20', 45 + minutes), skills,
});
export const PLAN: Schemas['DispatchPlan'] = {
  mode: 'Proposal', policyVersion: 9, timeZone: ZONE,
  items: [
    proposal(LAMP, '2027-01-20T07:00:00Z', 60),
    proposal(FILTER, '2027-01-20T08:00:00Z', 30),
    { ...proposal(LIFT, '2027-01-20T08:00:00Z', 300), refusal: LIFT.checkCode, person: null, startsAt: null, minutes: null, before: null, after: null },
  ],
};

export const HANDOVER: Schemas['ShiftHandoverItem'] = {
  id: id('f601'), fromName: ECE.name, toName: CAN.name, fromStartsAt: '2027-01-19T20:00:00Z', toStartsAt: PUMP_BOOKING.startsAt,
  reason: 'The spare part was missing.', note: 'The part comes at eight.', actorName: 'Ada Yılmaz', createdAt: '2027-01-20T03:00:00Z',
};

/** It ends on the last day of January, and its document is the certificate. */
export const ELECTRICAL_PROOF: Schemas['QualificationItem'] = {
  id: id('f701'), skillId: ELECTRICAL.id, skillName: ELECTRICAL.name, validFrom: '2026-01-15', validUntil: '2027-01-31', fileId: id('f711'), fileName: 'certificate.pdf',
};
export const OLD_PROOF: Schemas['QualificationItem'] = {
  id: id('f702'), skillId: FORKLIFT.id, skillName: FORKLIFT.name, validFrom: '2020-01-01', validUntil: '2020-12-31', fileId: null, fileName: null,
};

export const ZONES = `${ORG}/service-zones`;
export const LAB_ZONE: Schemas['ServiceZoneItem'] = {
  id: id('f801'), name: 'Laboratory round', isActive: true, places: [{ facilityId: SITE.id, locationId: BUILDING.id }], members: [CAN], version: 6,
};
/** It counts in a second site as well. */
export const WIDE_ZONE: Schemas['ServiceZoneItem'] = {
  id: id('f802'), name: 'Both sites', isActive: true, members: [ECE], version: 2,
  places: [{ facilityId: SITE.id, locationId: null }, { facilityId: OTHER_SITE.id, locationId: null }],
};

export const LEAVES = `${ORG}/leave-requests`;
export const OWN_LEAVES = `${LEAVES}/mine`;
export const CAN_LEAVE: Schemas['LeaveItem'] = {
  id: id('f901'), membershipId: CAN.id, name: CAN.name, firstDay: '2027-01-20', lastDay: '2027-01-22', status: 'Waiting',
  createdAt: '2027-01-10T08:00:00Z', decidedAt: null, version: 1,
};
/** The pump check is critical and Ece could do it. The maintenance has nobody else. */
export const CAN_IMPACT: Schemas['LeaveImpact'] = {
  leave: CAN_LEAVE, total: 2, critical: 1, isComplete: true,
  conflicts: [
    {
      bookingId: PUMP_BOOKING.id, bookingVersion: PUMP_BOOKING.version, startsAt: PUMP_BOOKING.startsAt, endsAt: PUMP_BOOKING.endsAt, dueAt: null,
      work: PUMP_BOOKING.work, maintenance: null, assigneeId: CAN.id, isCritical: true, deputies: [{ id: ECE.id, name: ECE.name }], deputyCount: 3,
    },
    {
      bookingId: null, bookingVersion: null, startsAt: null, endsAt: null, dueAt: '2027-01-21T14:00:00Z', work: null, assigneeId: CAN.id, isCritical: false,
      maintenance: { planId: id('f921'), periodOn: '2027-01-21', title: 'Monthly pump service', priority: 'Medium', facilityId: SITE.id }, deputies: [], deputyCount: 0,
    },
  ],
};

export const AFFECTED = `${PEOPLE}/affected`;
export const AFFECTED_WORK: Schemas['AffectedWork'] = {
  work: PUMP_BOOKING.work, assigneeId: CAN.id, assigneeName: CAN.name, reason: 'schedule.absent',
  bookingId: PUMP_BOOKING.id, bookingVersion: PUMP_BOOKING.version, startsAt: PUMP_BOOKING.startsAt, endsAt: PUMP_BOOKING.endsAt, dueAt: null,
};

export const CONFLICTS = `${ORG}/outside-people/conflicts`;
const outsideEntry = (last: string, person: typeof CAN, more: Partial<Schemas['OutsideConflictItem']>): Schemas['OutsideConflictItem'] => ({
  id: id(last), membershipId: person.id, name: person.name, conflict: 'Shift', review: 'Open', state: null, startsAt: null, endsAt: null, skillName: null,
  validFrom: null, validUntil: null, isWithdrawn: false, receivedAt: '2027-01-18T07:00:00Z', decidedAt: null, version: 2, ...more,
});
/** Outside he is there on the morning of the day on which he is away here. */
export const THERE_IN_LEAVE = outsideEntry('fa01', CAN, {
  conflict: 'Leave', state: 'Available', startsAt: '2027-01-22T05:00:00Z', endsAt: '2027-01-22T09:00:00Z', version: 5,
});
export const AWAY_IN_SHIFT = outsideEntry('fa02', ECE, { state: 'Away', startsAt: '2027-01-20T18:00:00Z', endsAt: '2027-01-21T04:00:00Z' });
/** Its last day is earlier than the one of our own proof. */
export const SHORT_PROOF = outsideEntry('fa03', CAN, { conflict: 'Qualification', skillName: ELECTRICAL.name, validFrom: '2026-01-15', validUntil: '2026-12-31' });
export const AWAY_IN_REQUEST = outsideEntry('fa04', CAN, {
  conflict: 'LeaveRequest', state: 'Away', startsAt: '2027-01-21T05:00:00Z', endsAt: '2027-01-21T14:00:00Z',
});
export const ALL_CONFLICTS = [THERE_IN_LEAVE, AWAY_IN_SHIFT, SHORT_PROOF, AWAY_IN_REQUEST];
/** An absence that an outside system sent. */
export const OUTSIDE_ABSENCE: Schemas['AbsenceItem'] = { id: id('f302'), startsAt: '2027-01-21T05:00:00Z', endsAt: '2027-01-21T14:00:00Z', isOutside: true };

const DAY_MS = 86_400_000;

/** Answers for people, shifts and the schedule like the server: only the days that were asked for. */
export function onWorkforce(api: FakeApi): FakeApi {
  const list = <T>(items: T[]) => () => ({ items, total: items.length });
  return api.on({
    [`GET ${PEOPLE}`]: list([CAN_AT_WORK, ECE_AT_WORK]),
    [`GET ${SHIFTS}`]: list([DAY_SHIFT, NIGHT_SHIFT]),
    [`GET ${SKILLS}`]: list([ELECTRICAL, FORKLIFT]),
    [`GET ${PEOPLE}/${CAN.id}/qualifications`]: () => [ELECTRICAL_PROOF, OLD_PROOF],
    [`GET ${PEOPLE}/mine/qualifications`]: () => [ELECTRICAL_PROOF],
    [`GET ${ZONES}`]: list([LAB_ZONE, WIDE_ZONE]),
    [`GET ${LEAVES}`]: list([CAN_LEAVE]),
    [`GET ${LEAVES}/${CAN_LEAVE.id}/impact`]: () => CAN_IMPACT,
    [`GET ${OWN_LEAVES}`]: list([CAN_LEAVE]),
    [`GET ${AFFECTED}`]: list([AFFECTED_WORK]),
    [`GET ${CONFLICTS}`]: list(ALL_CONFLICTS),
    [`GET ${POLICY}`]: () => ({ facilityId: SITE.id, mode: 'Proposal', version: 9 }),
    [`GET ${CAPACITY}`]: () => {
      const query = new URLSearchParams(api.asked(`GET ${CAPACITY}`).at(-1));
      const from = query.get('from') ?? '';
      const days = Number(query.get('days'));
      const end = new Date(Date.parse(from) + days * DAY_MS).toISOString().slice(0, from.length);
      const isShown = (day: string) => from <= day && day < end;
      const member = query.get('memberId');
      const items = [CAN_LOAD, ECE_LOAD].filter((person) => !member || person.id === member).map((person) => ({
        ...person, worked: person.worked.filter(({ startedAt }) => isShown(startedAt.slice(0, from.length))), shifts: person.shifts.filter(({ on }) => isShown(on)), bookings: person.bookings.filter(({ shiftOn }) => isShown(shiftOn)),
      }));
      return { timeZone: ZONE, from, days, items, total: items.length };
    },
    [`GET ${POOL}`]: list(OPEN_WORK),
    [`POST ${BOOKINGS}/preview`]: () => PREVIEW,
    [`POST ${DISPATCH}/preview`]: () => PLAN,
    [`GET ${ORG}/work-orders/${PUMP_CHECK.id}/handovers`]: () => [HANDOVER],
  });
}

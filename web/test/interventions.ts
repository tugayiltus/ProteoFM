import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import type { FakeApi } from './fakeApi';
import { BUILDING, OTHER_SITE, SITE } from './locations';
import {
  answerOf, CONDITIONS, DEMAND, FINDINGS, kind, KINDS_OF_WORK, LATE_TREND, LATE_WORK, number, OPERATION_ROUTE, operationServer, PART_USE, PART_VENDORS,
  PAUSED, REPEATED, text, type Cells,
} from './operationViews';
import { NIGHT, OPERATIONS } from './teams';
import { CLEANING, INSPECTION } from './workCatalog';
import { CAN, DRIP, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type OperationCell = Schemas['OperationCell'];
type OperationView = Schemas['OperationView'];

const ISTANBUL = 'Europe/Istanbul';
const NEW_YORK = 'America/New_York';
const term = (value: NonNullable<Schemas['OperationTerm']>): OperationCell => ({ term: value });
const gap = (value: NonNullable<Schemas['OperationGap']>): OperationCell => ({ gap: value });
const at = (value: string): OperationCell => ({ at: value });
const euros = (amount: number): OperationCell => ({ amounts: [{ currency: 'EUR', amount }] });

const HOURS_IN_DAY = 24;
/** One row for each hour of the clock of a site, busy or not. */
const dayOf = (site: string, timeZone: string, busy: Readonly<Record<number, Cells>>, idle: Cells) => (
  Array.from({ length: HOURS_IN_DAY }, (_, hour) => ({
    key: `${site}|${hour}`, timeZone,
    of: { Site: text(site), Hour: number(hour), Requests: number(0), Opened: number(0), Worked: number(0), NetMinutes: gap('NoTime'), ...idle, ...busy[hour] },
  }))
);
/** The same moment is eight in the morning at one site and midnight at the other. Only the first one plans its people here. */
export const DEMAND_ANSWER = answerOf(DEMAND, { Requests: number(3), Opened: number(6), Worked: number(2), NetMinutes: number(150), CapacityMinutes: gap('NoRight') }, [
  ...dayOf(SITE.name, ISTANBUL, {
    8: { Shift: text('Day'), Requests: number(3), Opened: number(4), Worked: number(2), NetMinutes: number(90), CapacityMinutes: number(120) },
    9: { Shift: text('Day'), Worked: number(1), NetMinutes: number(60), CapacityMinutes: number(60) },
  }, { CapacityMinutes: number(0) }),
  ...dayOf(OTHER_SITE.name, NEW_YORK, { 0: { Opened: number(2) } }, { Shift: gap('NoRight'), CapacityMinutes: gap('NoRight') }),
]);

export const KINDS_ANSWER = answerOf(KINDS_OF_WORK, { Works: number(6), Open: number(2), Completed: number(4) }, [
  { key: 'inspection', of: { WorkGroup: term('WorkOfInspection'), WorkType: kind(INSPECTION), Site: text(SITE.name), Building: text(BUILDING.name), Works: number(4), Open: number(1), Completed: number(3) } },
  { key: 'other', of: { WorkGroup: term('OtherWork'), WorkType: kind(CLEANING), Site: text(SITE.name), Building: text(BUILDING.name), Works: number(2), Open: number(1), Completed: number(1) } },
]);

/** One work was opened again twice, one check came back by plan, and the pump leaked once more. Three facts, three numbers. */
export const REPEATED_ANSWER = answerOf(REPEATED, { Faults: number(3), RepeatedFaults: number(1), PlannedRepeats: number(1), Reopened: number(1), Reopenings: number(2) }, [
  {
    key: 'pump-leak', of: {
      Site: text(SITE.name), Asset: text(BOOSTER.name), FaultKind: text('Leak'), Faults: number(2), RepeatedFaults: number(1), PlannedRepeats: number(1),
      Reopened: number(1), Reopenings: number(2),
    },
  },
  {
    key: 'pump-unknown', of: {
      Site: text(SITE.name), Asset: text(BOOSTER.name), FaultKind: gap('NoFaultKind'), Faults: number(1), RepeatedFaults: gap('NoFaultKind'),
      PlannedRepeats: number(0), Reopened: number(0), Reopenings: number(0),
    },
  },
], { repeatDays: 30 });

export const PLANNER_STEPS: Schemas['OperationActions'] = {
  version: 9, isCall: false, canAssign: true, canResume: false, canContinue: false, canPostpone: true, canCancel: true,
};

/** Late work of a person, and work in time that nobody has. Both were due at the same moment, each on the clock of its site. */
export const LATE_ANSWER = answerOf(LATE_WORK, { Late: number(1), Unassigned: number(1), Works: number(2) }, [
  {
    key: PUMP_CHECK.id, workOrderId: PUMP_CHECK.id, timeZone: ISTANBUL, actions: PLANNER_STEPS, of: {
      Number: text(PUMP_CHECK.number), Title: text(PUMP_CHECK.title), Site: text(SITE.name), WorkType: kind(INSPECTION), Priority: { priority: 'High' },
      Status: { status: 'Assigned' }, FirstDueAt: at('2027-01-03T06:00:00Z'), DueAt: at('2027-01-04T06:00:00Z'), LeftMinutes: number(-1620),
      Person: text(CAN.name), Late: number(1), Unassigned: number(0), Works: number(1),
    },
  },
  {
    key: DRIP.id, workOrderId: DRIP.id, timeZone: NEW_YORK, of: {
      Number: text(DRIP.number), Title: text(DRIP.title), Site: text(OTHER_SITE.name), WorkType: kind(INSPECTION), Priority: { priority: 'Low' },
      Status: { status: 'Open' }, FirstDueAt: at('2027-01-03T06:00:00Z'), DueAt: at('2027-01-05T10:00:00Z'), LeftMinutes: number(60),
      Late: number(0), Unassigned: number(1), Works: number(1),
    },
  },
]);

const stretch = (key: string, state: NonNullable<Schemas['OperationTerm']>, from: string, until: string, minutes: Cells) => ({
  key, timeZone: ISTANBUL, of: { Asset: text(BOOSTER.name), Site: text(SITE.name), Condition: term(state), FromAt: at(from), UntilAt: at(until), ...minutes },
});
/** One day of a pump on the clock of its site: it ran, it stood by plan, it broke down, and then nobody wrote anything. */
export const CONDITION_ANSWER = answerOf(CONDITIONS, {
  RunningMinutes: number(480), PlannedStopMinutes: number(120), UnplannedStopMinutes: number(240), UnknownMinutes: number(600),
}, [
  stretch('pump|1', 'AssetRunning', '2027-01-03T21:00:00Z', '2027-01-04T05:00:00Z', { RunningMinutes: number(480) }),
  stretch('pump|2', 'AssetPlannedStop', '2027-01-04T05:00:00Z', '2027-01-04T07:00:00Z', { PlannedStopMinutes: number(120) }),
  stretch('pump|3', 'AssetUnplannedStop', '2027-01-04T07:00:00Z', '2027-01-04T11:00:00Z', { UnplannedStopMinutes: number(240) }),
  stretch('pump|4', 'AssetUnknown', '2027-01-04T11:00:00Z', '2027-01-04T21:00:00Z', { UnknownMinutes: number(600) }),
]);

/** Four of eight works were late, one of four before. A building without earlier work has nothing to compare with. */
export const LATE_TREND_ANSWER = answerOf(LATE_TREND, {
  Works: number(14), WithTarget: number(10), Late: number(5), LateRate: number(50), PreviousWorks: number(4), PreviousLateRate: number(25), RateDifference: number(25),
}, [
  {
    key: 'main', of: {
      Site: text(SITE.name), Building: text(BUILDING.name), Department: text(OPERATIONS.name), Works: number(12), WithTarget: number(8), Late: number(4),
      LateRate: number(50), PreviousWorks: number(4), PreviousLateRate: number(25), RateDifference: number(25),
    },
  },
  {
    key: 'west', of: {
      Site: text(OTHER_SITE.name), Works: number(2), WithTarget: number(2), Late: number(1), LateRate: number(50), PreviousWorks: number(0),
      PreviousLateRate: gap('NoSamples'), RateDifference: gap('NoSamples'),
    },
  },
]);

export const VENDOR_ANSWER = answerOf(PART_VENDORS, { Received: number(10), PaidAmount: euros(125) }, [
  {
    key: 'nord-filter', of: {
      Site: text(SITE.name), Vendor: text('Nordwell'), Part: text('Air filter'), Unit: { unit: 'Piece' }, Month: { day: '2027-01-01' }, Received: number(10),
      UnitPrice: euros(12.5), PaidAmount: euros(125), Used: number(4), Faults: number(2), SupplierLink: term('LinkUncertain'),
    },
  },
  {
    key: 'no-vendor', of: {
      Site: text(SITE.name), Vendor: gap('NoPurchase'), Part: text('Seal'), Unit: { unit: 'Piece' }, UnitPrice: gap('NoPurchase'), PaidAmount: gap('NoPurchase'),
      Used: number(1), Faults: number(0), SupplierLink: gap('NoPurchase'),
    },
  },
]);

export const INSPECTION_ID = '0199b3a0-0000-7000-8000-00000000d601';
const INSPECTED: Cells = {
  Site: text(SITE.name), Asset: text(BOOSTER.name), Score: number(80), Answered: number(9), AnsweredRate: number(90), CriticalFailures: number(1),
  FindingCount: number(3), Corrected: number(2), CorrectionMinutes: number(2880), Signatures: number(1), Works: number(1),
};
/** The number of signatures is in both rows, but only the first inspection may be read by this person. */
export const FINDINGS_ANSWER = answerOf(FINDINGS, { FindingCount: number(6), Corrected: number(4), Signatures: number(2) }, [
  {
    key: 'round', timeZone: ISTANBUL, inspectionId: INSPECTION_ID, of: {
      ...INSPECTED, HandedInAt: at('2027-01-04T06:00:00Z'), Title: text('Fire doors'), Conformity: term('InspectionNonconforming'),
    },
  },
  {
    key: 'closed', timeZone: ISTANBUL, of: {
      ...INSPECTED, HandedInAt: at('2027-01-03T06:00:00Z'), Title: text('Pump room'), Conformity: term('InspectionConforming'),
    },
  },
]);

/** The clock of the target stands while the work is paused. The age of the pause goes on: three days here. */
export const PAUSED_ANSWER = answerOf(PAUSED, { TotalWaitingMinutes: number(4500), Works: number(1) }, [{
  key: PUMP_CHECK.id, workOrderId: PUMP_CHECK.id, timeZone: ISTANBUL,
  actions: { ...PLANNER_STEPS, canAssign: false, canResume: true }, of: {
    Number: text(PUMP_CHECK.number), Title: text(PUMP_CHECK.title), Site: text(SITE.name), WorkType: kind(INSPECTION), Priority: { priority: 'High' },
    HoldReason: term('HeldForParts'), Reason: text('The seal is on its way.'), PausedAt: at('2027-01-02T09:00:00Z'), PausedMinutes: number(4320),
    TotalWaitingMinutes: number(4500), LastAction: term('ActionCommented'), LastActionAt: at('2027-01-04T06:00:00Z'), Team: text(NIGHT.name),
    Person: text(CAN.name), DueAt: at('2027-01-04T21:30:00Z'), Works: number(1),
  },
}]);

const FILTER: Cells = { Site: text(SITE.name), Part: text('Air filter'), Unit: { unit: 'Piece' }, Vendor: text('Nordwell'), SupplierLink: term('LinkUncertain') };
/** The pumps used more filters than the fans, but they also ran forty times as long. The boilers did not run, so they have no rate. */
export const USE_ANSWER = answerOf(PART_USE, { Uses: number(17), Used: gap('NotComparable') }, [
  {
    key: 'pumps', of: {
      ...FILTER, AssetGroup: text('Pumps'), AssetCount: number(4), Uses: number(10), Used: number(10), AssetsWithHours: number(4), RunningMinutes: number(240_000),
      UsePerHour: number(0.0025), CostPerUse: euros(12.5), Intervals: number(6), ChangeDays: number(30),
    },
  },
  {
    key: 'fans', of: {
      ...FILTER, AssetGroup: text('Fans'), AssetCount: number(2), Uses: number(5), Used: number(5), AssetsWithHours: number(2), RunningMinutes: number(6000),
      UsePerHour: number(0.05), CostPerUse: euros(12.5), Intervals: number(3), ChangeDays: number(12),
    },
  },
  {
    key: 'boilers', of: {
      ...FILTER, AssetGroup: text('Boilers'), AssetCount: number(1), Uses: number(2), Used: number(2), AssetsWithHours: number(1), RunningMinutes: number(0),
      UsePerHour: gap('NoHours'), CostPerUse: gap('NoPurchase'), Intervals: number(0), ChangeDays: gap('NoSamples'),
    },
  },
]);

const ANSWERS = [
  DEMAND_ANSWER, KINDS_ANSWER, REPEATED_ANSWER, LATE_ANSWER, CONDITION_ANSWER, LATE_TREND_ANSWER, VENDOR_ANSWER, FINDINGS_ANSWER, PAUSED_ANSWER, USE_ANSWER,
];

/** One page of the rows, cut out as the server does it. */
function pageOf(answer: OperationView, query: URLSearchParams | undefined): OperationView {
  const [page, size] = [Number(query?.get('page')), Number(query?.get('pageSize'))];
  return { ...answer, rows: { ...answer.rows, items: answer.rows.items.slice((page - 1) * size, page * size) } };
}

/** The answers for the views from which a manager steps in. */
export function onInterventions(api: FakeApi): FakeApi {
  for (const answer of ANSWERS) {
    api.on({ [`GET ${OPERATION_ROUTE}/${answer.id}`]: (_body, _path, query) => pageOf(answer, query) });
  }

  return api;
}

export const interventionServer = (...rights: Schemas['Permission'][]) => onInterventions(operationServer(...rights));

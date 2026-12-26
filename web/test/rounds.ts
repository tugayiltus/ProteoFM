import type { components } from '../src/api/schema';
import { problem, type Handler, type Reply } from './fakeApi';
import { BUILDING, FLOOR, SITE } from './locations';
import { NORTH } from './people';
import { PUMP_ROUND } from './procedures';
import { CAN, ECE } from './workOrders';

type Schemas = components['schemas'];
type Program = Schemas['InspectionProgramDetails'];
type Round = Schemas['InspectionRoundDetails'];
type Checkpoint = Schemas['RoundCheckpointItem'];
type Item = Schemas['InspectionRoundItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000003${last}`;
const NOW = '2027-01-04T06:10:00Z';

export const PROGRAMS = `/orgs/${NORTH.id}/inspection-programs`;
export const ROUNDS = `/orgs/${NORTH.id}/inspection-rounds`;
export const HISTORY = `/orgs/${NORTH.id}/reports/inspections/weekly`;

const PUMP = { id: id('b1'), code: 'P-1', name: 'Circulation pump', isSample: false };

/** Every morning at nine: the pump in the laboratory, then the second floor. */
export const MORNING: Program = {
  id: id('01'), version: 3, createdAt: '2026-12-01T08:00:00Z', canChange: true, canStart: true,
  item: {
    id: id('01'), name: 'Morning round', facilityId: SITE.id, facilityName: SITE.name, teamName: null, unit: 'Day', every: 1, startsOn: '2027-01-01',
    endsOn: null, localMinute: 540, timeZone: 'Europe/Istanbul', windowMinutes: 120, isActive: true, checkpoints: 2, nextAt: '2027-01-05T06:00:00Z',
  },
  terms: {
    name: 'Morning round', teamId: null, unit: 'Day', every: 1, startsOn: '2027-01-01', endsOn: null, localMinute: 540, timeZone: 'Europe/Istanbul',
    months: [], skippedDays: [], windowMinutes: 120, isActive: true,
    checkpoints: [
      { locationId: BUILDING.id, assetId: PUMP.id, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: 'The key hangs at the reception.' },
      { locationId: FLOOR.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: ECE.id, hint: null },
    ],
  },
  labels: [
    { path: [SITE.name, BUILDING.name], asset: PUMP, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
    { path: [SITE.name, BUILDING.name, FLOOR.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: ECE.name },
  ],
};

export const WAITING_ROUND: Item = {
  id: id('11'), programId: MORNING.id, programName: 'Morning round', facilityId: SITE.id, facilityName: SITE.name, teamName: null,
  timeZone: 'Europe/Istanbul', state: 'Waiting', periodOn: '2027-01-04', startsAt: '2027-01-04T06:00:00Z', dueAt: '2027-01-04T08:00:00Z',
  startedAt: null, finishedAt: null, checkpoints: 2, settled: 0, score: null, isNonconforming: null,
};
export const FINISHED_ROUND: Item = {
  ...WAITING_ROUND, id: id('12'), state: 'Finished', startedAt: NOW, finishedAt: '2027-01-04T07:00:00Z', settled: 2, score: 66.67, isNonconforming: true,
};
export const MISSED_ROUND: Item = { ...WAITING_ROUND, id: id('13'), state: 'Missed', periodOn: '2027-01-03' };

const stop = (position: number, more: Partial<Checkpoint> = {}): Checkpoint => {
  const label = MORNING.labels[position - 1];
  return {
    id: id(`2${position}`), position, path: label?.path ?? [], asset: label?.asset ?? null, hint: MORNING.terms.checkpoints[position - 1]?.hint ?? null,
    procedure: { procedureId: PUMP_ROUND.id, number: 2, title: PUMP_ROUND.title }, assigneeName: label?.assigneeName ?? null, inspectionId: null,
    inspectionStatus: null, score: null, isNonconforming: null, outcome: null, outcomeReason: null, outcomeByName: null, outcomeAt: null,
    canOpen: false, canSettle: false, ...more,
  };
};
export const FIRST_STOP = stop(1);
export const SECOND_STOP = stop(2);

/** A round with the order of the server: only the next checkpoint can be opened or settled. */
export function roundServer({ item = WAITING_ROUND, inspection = id('31') }: { item?: Item; inspection?: string } = {}) {
  const isOver = item.state === 'Finished' || item.state === 'Missed';
  const state = { item, stops: [FIRST_STOP, SECOND_STOP], isOver };
  const one = `${ROUNDS}/${item.id}`;
  const next = () => (state.isOver ? undefined : state.stops.find((each) => each.outcome === null && each.inspectionStatus !== 'HandedIn'));
  const details = (): Round => {
    const current = next();
    return {
      id: item.id, createdByName: null, createdAt: '2027-01-04T05:55:00Z', nextCheckpointId: current?.id ?? null, item: state.item,
      checkpoints: state.stops.map((each) => ({
        ...each, canOpen: each === current && each.inspectionId === null, canSettle: each === current && each.inspectionId === null,
      })),
    };
  };
  const change = (checkpoint: string, more: Partial<Checkpoint>) => {
    state.stops = state.stops.map((each) => (each.id === checkpoint ? { ...each, ...more } : each));
    const settled = state.stops.filter((each) => each.outcome !== null || each.inspectionStatus === 'HandedIn').length;
    state.isOver = settled === state.stops.length;
    state.item = {
      ...state.item, settled, startedAt: state.item.startedAt ?? NOW, state: state.isOver ? 'Finished' : 'InProgress', finishedAt: state.isOver ? NOW : null,
    };
  };
  const routes: Record<string, Handler | Reply> = { [`GET ${one}`]: details };
  for (const { id: checkpoint } of state.stops) {
    const guarded = (step: () => Reply): Reply => (next()?.id === checkpoint ? step() : problem(409, 'inspection_round.not_next'));
    routes[`POST ${one}/checkpoints/${checkpoint}/open`] = () => guarded(() => {
      change(checkpoint, { inspectionId: inspection, inspectionStatus: 'Open' });
      return { id: inspection };
    });
    routes[`POST ${one}/checkpoints/${checkpoint}/settle`] = (body) => guarded(() => {
      const { outcome, reason } = body as Schemas['CheckpointSettlement'];
      change(checkpoint, { outcome, outcomeReason: reason, outcomeByName: CAN.name, outcomeAt: NOW });
      return details();
    });
  }

  return {
    routes,
    state,
    /** The inspection of a checkpoint is handed in, so the next one can begin. */
    handIn: (checkpoint: string, score: number | null, isNonconforming = false) => {
      change(checkpoint, { inspectionId: inspection, inspectionStatus: 'HandedIn', score, isNonconforming });
    },
  };
}

const NOTHING = { planned: 0, done: 0, late: 0, missed: 0, nonconforming: 0, score: null, scored: 0 };

export const WEEKS: Schemas['InspectionHistory'] = {
  asOf: '2027-01-12T09:00:00Z', from: '2027-01-04', to: '2027-01-17', by: 'Program',
  groups: [
    { id: MORNING.id, name: 'Morning round', weeks: [
      {
        weekOn: '2027-01-04', rounds: { planned: 7, done: 5, late: 1, missed: 2, nonconforming: 1, score: 83.33, scored: 4 },
        inspections: { planned: 14, done: 10, late: 3, missed: 4, nonconforming: 1, score: 90, scored: 9 },
      },
      { weekOn: '2027-01-11', rounds: { ...NOTHING, planned: 2 }, inspections: NOTHING },
    ] },
    { id: null, name: null, weeks: [{ weekOn: '2027-01-04', rounds: NOTHING, inspections: { ...NOTHING, planned: 1, done: 1 } }] },
  ],
};

/** The programs, their rounds and the history, as the pages read them. */
export const inspectionRounds = (): Record<string, Handler | Reply> => ({
  [`GET ${PROGRAMS}`]: () => ({ items: [MORNING.item, { ...MORNING.item, id: id('02'), name: 'Night round', isActive: false, nextAt: null }], total: 60 }),
  [`GET ${PROGRAMS}/${MORNING.id}`]: () => MORNING,
  [`GET ${ROUNDS}`]: () => ({ items: [WAITING_ROUND, FINISHED_ROUND, MISSED_ROUND], total: 60 }),
  ...roundServer().routes,
  ...roundServer({ item: FINISHED_ROUND }).routes,
  ...roundServer({ item: MISSED_ROUND }).routes,
  [`GET ${HISTORY}`]: () => WEEKS,
});

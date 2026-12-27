import type { components } from '../src/api/schema';
import { problem, type FakeApi, type Handler, type Reply } from './fakeApi';
import { LABEL_CODE } from './labels';
import { BUILDING, FLOOR, SITE, TREE, type LocationItem } from './locations';
import { NORTH } from './people';
import { PUMP_ROUND } from './procedures';
import { CAN, ECE, PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];
type Program = Schemas['CleaningProgramDetails'];
type Round = Schemas['CleaningRoundDetails'];
type Item = Schemas['CleaningRoundItem'];
type Place = Schemas['CleaningCheckpointItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000005${last}`;
const NOW = '2027-01-04T06:10:00Z';

export const CLEANING_PROGRAMS = `/orgs/${NORTH.id}/cleaning/programs`;
export const CLEANING_ROUNDS = `/orgs/${NORTH.id}/cleaning/rounds`;

export const CLEANING_REPORT = `/orgs/${NORTH.id}/reports/cleaning`;

export const HALL: LocationItem = { ...FLOOR, id: id('71'), parentId: BUILDING.id, kind: 'Area', code: 'B1-H', name: 'Entrance hall' };
export const CLEANING_TREE = [...TREE, HALL];

/** Every morning at nine: the laboratory, its hall and the second floor. */
export const MORNING_CLEANING: Program = {
  id: id('01'),
  zoneName: BUILDING.name,
  cleaning: { zoneId: BUILDING.id, shift: 'Morning', products: ['Floor cleaner', 'Glass cleaner'], equipment: ['Mop'] },
  program: {
    id: id('01'), version: 3, createdAt: '2026-12-01T08:00:00Z', canChange: true, canStart: true,
    item: {
      id: id('01'), name: 'Laboratory cleaning', facilityId: SITE.id, facilityName: SITE.name, teamName: null, unit: 'Day', every: 1, startsOn: '2027-01-01',
      endsOn: null, localMinute: 540, timeZone: 'Europe/Istanbul', windowMinutes: 120, isActive: true, checkpoints: 3, nextAt: '2027-01-05T06:00:00Z',
    },
    terms: {
      name: 'Laboratory cleaning', teamId: null, unit: 'Day', every: 1, startsOn: '2027-01-01', endsOn: null, localMinute: 540, timeZone: 'Europe/Istanbul',
      months: [], skippedDays: [], windowMinutes: 120, isActive: true,
      checkpoints: [
        { locationId: BUILDING.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: 'The key hangs at the reception.' },
        { locationId: HALL.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: null },
        { locationId: FLOOR.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: ECE.id, hint: null },
      ],
    },
    labels: [
      { path: [SITE.name, BUILDING.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
      { path: [SITE.name, BUILDING.name, HALL.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
      { path: [SITE.name, BUILDING.name, FLOOR.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: ECE.name },
    ],
  },
};

export const WAITING_CLEANING: Item = {
  id: id('11'), state: 'Waiting', zoneId: BUILDING.id, zoneName: BUILDING.name, shift: 'Morning', products: ['Floor cleaner', 'Glass cleaner'],
  equipment: ['Mop'], confirmed: 0, cleaned: 0, isComplete: false, repeats: null, repeatsRoundId: null,
  round: {
    id: id('11'), programId: MORNING_CLEANING.id, programName: 'Laboratory cleaning', facilityId: SITE.id, facilityName: SITE.name, teamName: null,
    timeZone: 'Europe/Istanbul', state: 'Waiting', periodOn: '2027-01-04', startsAt: '2027-01-04T06:00:00Z', dueAt: '2027-01-04T08:00:00Z',
    startedAt: null, finishedAt: null, checkpoints: 3, settled: 0, score: null, isNonconforming: null,
  },
};
export const MAKE_UP: Item = {
  ...WAITING_CLEANING, id: id('12'), repeats: 'MakeUp', repeatsRoundId: WAITING_CLEANING.id, round: { ...WAITING_CLEANING.round, id: id('12'), checkpoints: 1 },
};
export const MISSED_CLEANING: Item = {
  ...WAITING_CLEANING, id: id('13'), state: 'Missed', round: { ...WAITING_CLEANING.round, id: id('13'), state: 'Missed' },
};
export const PLACE_WORK = id('31');

const place = (position: number): Place => {
  const label = MORNING_CLEANING.program.labels[position - 1];
  return {
    confirmedAt: null, confirmedByName: null, followUpWorkOrderId: null,
    stop: {
      id: id(`2${position}`), position, path: label?.path ?? [], asset: null, hint: MORNING_CLEANING.program.terms.checkpoints[position - 1]?.hint ?? null,
      procedure: { procedureId: PUMP_ROUND.id, number: 2, title: PUMP_ROUND.title }, assigneeName: label?.assigneeName ?? null, inspectionId: null,
      inspectionStatus: null, score: null, isNonconforming: null, outcome: null, outcomeReason: null, outcomeByName: null, outcomeAt: null,
      canOpen: false, canSettle: false,
    },
  };
};
export const PLACES = [place(1), place(2), place(3)] as const;
export const [FIRST_PLACE, SECOND_PLACE, THIRD_PLACE] = PLACES;

const isDone = ({ stop }: Place) => stop.outcome !== null || stop.inspectionStatus === 'HandedIn';

/** A round with the rules of the server: the places in their order, the code of the label, and one check at the end. */
export function cleaningServer({ item = WAITING_CLEANING, canCheck = true }: { item?: Item; canCheck?: boolean } = {}) {
  const state = { places: [...PLACES] as Place[], check: null as Round['check'] };
  const one = `${CLEANING_ROUNDS}/${item.id}`;
  const next = () => (item.state === 'Missed' ? undefined : state.places.find((each) => !isDone(each)));
  const read = (): Round => {
    const current = next();
    const cleaned = state.places.filter(({ stop }) => stop.inspectionStatus === 'HandedIn').length;
    const settled = state.places.filter(isDone).length;
    const isOver = settled === state.places.length;
    const isComplete = cleaned === state.places.length;
    const ended = state.check?.verdict === 'CleanAgain' ? 'SentBack' : !isComplete ? 'Incomplete' : state.check ? 'Accepted' : 'AwaitingCheck';
    const now = isOver ? ended : state.places.some(({ confirmedAt }) => confirmedAt !== null) || settled > 0 ? 'InProgress' : item.state;
    return {
      id: item.id, createdByName: null, createdAt: '2027-01-04T05:55:00Z', nextCheckpointId: current?.stop.id ?? null,
      item: { ...item, state: now, cleaned, isComplete, confirmed: state.places.filter(({ confirmedAt }) => confirmedAt !== null).length },
      checkpoints: state.places.map((each) => {
        const isOpen = each === current && each.stop.inspectionId === null;
        return { ...each, stop: { ...each.stop, canOpen: isOpen, canSettle: isOpen } };
      }),
      check: state.check, makeUpRoundId: isOver && !isComplete ? MAKE_UP.id : null, againRoundId: state.check?.verdict === 'CleanAgain' ? id('14') : null,
      canCheck: canCheck && isOver && state.check === null,
    };
  };
  const change = (checkpoint: string, more: Partial<Place['stop']>, rest: Partial<Place> = {}) => {
    state.places = state.places.map((each) => (each.stop.id === checkpoint ? { ...each, ...rest, stop: { ...each.stop, ...more } } : each));
  };
  const routes: Record<string, Handler | Reply> = {
    [`GET ${one}`]: read,
    // The page of the work at a place has its own tests. Here only the way to it counts.
    [`GET /orgs/${NORTH.id}/inspections/${PLACE_WORK}`]: () => problem(404, 'not_found'),
    [`POST ${one}/check`]: (body) => {
      const { verdict, reason } = body as Schemas['CleaningDecision'];
      state.check = { verdict, reason, checkedByName: 'Ada Yılmaz', checkedAt: NOW };
      return read();
    },
  };
  for (const { stop: { id: checkpoint } } of state.places) {
    const guarded = (step: () => Reply): Reply => (next()?.stop.id === checkpoint ? step() : problem(409, 'inspection_round.not_next'));
    routes[`POST ${one}/checkpoints/${checkpoint}/confirm`] = (body) => guarded(() => {
      if ((body as { code: string }).code !== LABEL_CODE) {
        return problem(409, 'cleaning.wrong_place');
      }

      change(checkpoint, { inspectionId: PLACE_WORK, inspectionStatus: 'Open' }, { confirmedAt: NOW, confirmedByName: CAN.name });
      return { id: PLACE_WORK };
    });
    routes[`POST ${one}/checkpoints/${checkpoint}/leave-out`] = (body) => guarded(() => {
      const { reason } = body as { reason: string };
      change(checkpoint, { outcome: 'LeftOut', outcomeReason: reason, outcomeByName: CAN.name, outcomeAt: NOW });
      return read();
    });
  }

  return {
    routes,
    /** The work at a place is handed in, so the next one can begin. A nonconformity that came back has its work already. */
    handIn: (checkpoint: string, isNonconforming = false) => change(
      checkpoint, { inspectionId: PLACE_WORK, inspectionStatus: 'HandedIn', isNonconforming },
      { confirmedAt: NOW, confirmedByName: CAN.name, followUpWorkOrderId: isNonconforming ? PUMP_CHECK.id : null },
    ),
  };
}

const paused = { ...MORNING_CLEANING.program.item, id: id('02'), name: 'Night cleaning', isActive: false, nextAt: null };
const zone = { zoneId: BUILDING.id, zoneName: BUILDING.name, shift: 'Morning' };

const counted = { facilityId: SITE.id, facilityName: SITE.name, zoneId: BUILDING.id, zoneName: BUILDING.name };
/** Two shifts of one zone. The evening left places out. */
export const CLEANING_COUNTS: Schemas['CleaningReportRow'][] = [
  { ...counted, shift: 'Evening', rounds: 4, completeRounds: 2, planned: 12, done: 9, madeUp: 3, cleanedAgain: 0 },
  { ...counted, shift: 'Morning', rounds: 5, completeRounds: 5, planned: 15, done: 15, madeUp: 0, cleanedAgain: 2 },
];

/** Answers for the programs and their rounds, as the pages read them. */
export const onCleaning = (api: FakeApi): FakeApi => api.on({
  [`GET ${CLEANING_PROGRAMS}`]: () => ({
    items: [{ id: MORNING_CLEANING.id, program: MORNING_CLEANING.program.item, ...zone }, { id: paused.id, program: paused, ...zone }], total: 60,
  }),
  [`GET ${CLEANING_PROGRAMS}/${MORNING_CLEANING.id}`]: () => MORNING_CLEANING,
  [`GET ${CLEANING_ROUNDS}`]: () => ({ items: [WAITING_CLEANING, MAKE_UP, MISSED_CLEANING], total: 60 }),
  [`GET ${CLEANING_REPORT}`]: () => CLEANING_COUNTS,
  ...cleaningServer().routes,
  ...cleaningServer({ item: MAKE_UP }).routes,
  ...cleaningServer({ item: MISSED_CLEANING }).routes,
});

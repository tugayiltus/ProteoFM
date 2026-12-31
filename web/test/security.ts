import type { components } from '../src/api/schema';
import { problem, type FakeApi, type Handler, type Reply } from './fakeApi';
import { PHOTO } from './files';
import { LABEL_CODE } from './labels';
import { BUILDING, FLOOR, SITE } from './locations';
import { NORTH } from './people';
import { PUMP_ROUND } from './procedures';
import { CAN, ECE } from './workOrders';

type Schemas = components['schemas'];
type Route = Schemas['PatrolProgramDetails'];
type Patrol = Schemas['PatrolItem'];
type Point = Schemas['PatrolPointItem'];
type Incident = Schemas['IncidentItem'];
type IncidentPage = Schemas['IncidentDetails'];
type Handover = Schemas['HandoverItem'];
type Visitor = Schemas['VisitorItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000006${last}`;
const NOW = '2027-01-04T20:10:00Z';
const ADA = 'Ada Yılmaz';
const ZONE = 'Europe/Istanbul';

const SECURITY = `/orgs/${NORTH.id}/security`;
export const PATROL_ROUTES = `${SECURITY}/patrol-programs`;
export const PATROLS = `${SECURITY}/patrols`;
export const INCIDENTS = `${SECURITY}/incidents`;
export const HANDOVERS = `${SECURITY}/handovers`;
export const VISITORS = `${SECURITY}/visitors`;
export const PEOPLE = `${SECURITY}/people`;
export const PATROL_REPORT = `/orgs/${NORTH.id}/reports/patrols`;
export const INCIDENT_REPORT = `/orgs/${NORTH.id}/reports/incidents`;

/** Every night at eleven: the laboratory, its second floor, and the laboratory once more. */
export const NIGHT_ROUTE: Route = {
  id: id('01'),
  patrol: { shift: 'Night' },
  program: {
    id: id('01'), version: 3, createdAt: '2026-12-01T08:00:00Z', canChange: true, canStart: true,
    item: {
      id: id('01'), name: 'Night patrol', facilityId: SITE.id, facilityName: SITE.name, teamName: null, unit: 'Day', every: 1, startsOn: '2027-01-01',
      endsOn: null, localMinute: 1380, timeZone: ZONE, windowMinutes: 60, isActive: true, checkpoints: 3, nextAt: '2027-01-05T20:00:00Z',
    },
    terms: {
      name: 'Night patrol', teamId: null, unit: 'Day', every: 1, startsOn: '2027-01-01', endsOn: null, localMinute: 1380, timeZone: ZONE,
      months: [], skippedDays: [], windowMinutes: 60, isActive: true,
      checkpoints: [
        { locationId: BUILDING.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: 'Check the back door.' },
        { locationId: FLOOR.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: null },
        { locationId: BUILDING.id, assetId: null, procedureId: PUMP_ROUND.id, assigneeId: CAN.id, hint: null },
      ],
    },
    labels: [
      { path: [SITE.name, BUILDING.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
      { path: [SITE.name, BUILDING.name, FLOOR.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
      { path: [SITE.name, BUILDING.name], asset: null, procedureTitle: PUMP_ROUND.title, assigneeName: CAN.name },
    ],
  },
};
const paused = { ...NIGHT_ROUTE.program.item, id: id('02'), name: 'Weekend patrol', isActive: false, nextAt: null };

export const WAITING_PATROL: Patrol = {
  id: id('11'), shift: 'Night', visited: 0, missed: 0,
  round: {
    id: id('11'), programId: NIGHT_ROUTE.id, programName: 'Night patrol', facilityId: SITE.id, facilityName: SITE.name, teamName: null,
    timeZone: ZONE, state: 'Waiting', periodOn: '2027-01-04', startsAt: '2027-01-04T20:00:00Z', dueAt: '2027-01-04T21:00:00Z',
    startedAt: null, finishedAt: null, checkpoints: 3, settled: 0, score: null, isNonconforming: null,
  },
};
/** Nobody began it in time, so all of its points were missed and raised. */
export const MISSED_PATROL: Patrol = {
  ...WAITING_PATROL, id: id('12'), missed: 3, round: { ...WAITING_PATROL.round, id: id('12'), state: 'Missed', periodOn: '2027-01-03' },
};
export const POINT_WORK = id('31');
export const RAISED_AT = '2027-01-04T21:05:00Z';

const point = (position: number): Point => {
  const label = NIGHT_ROUTE.program.labels[position - 1];
  return {
    visitedAt: null, visitedByName: null, missedReason: null, raisedAt: null,
    stop: {
      id: id(`2${position}`), position, path: label?.path ?? [], asset: null, hint: NIGHT_ROUTE.program.terms.checkpoints[position - 1]?.hint ?? null,
      procedure: { procedureId: PUMP_ROUND.id, number: 2, title: PUMP_ROUND.title }, assigneeName: label?.assigneeName ?? null, inspectionId: null,
      inspectionStatus: null, score: null, isNonconforming: null, outcome: null, outcomeReason: null, outcomeByName: null, outcomeAt: null,
      canOpen: false, canSettle: false,
    },
  };
};
export const POINTS = [point(1), point(2), point(3)] as const;
export const [FIRST_POINT, SECOND_POINT, THIRD_POINT] = POINTS;

/** A patrol with the rules of the server: the points in their order, and the code of the label. */
export function patrolServer({ item = WAITING_PATROL }: { item?: Patrol } = {}) {
  const isMissed = item.round.state === 'Missed';
  const state = { points: POINTS.map((one): Point => (isMissed ? { ...one, missedReason: 'NotVisited', raisedAt: RAISED_AT } : one)) };
  const one = `${PATROLS}/${item.id}`;
  const isDone = ({ stop }: Point) => stop.outcome !== null || stop.inspectionStatus === 'HandedIn';
  const next = () => (isMissed ? undefined : state.points.find((each) => !isDone(each)));
  const read = (): Schemas['PatrolDetails'] => {
    const current = next();
    const settled = state.points.filter(isDone).length;
    const isBegun = state.points.some(({ stop }) => stop.inspectionId !== null || stop.outcome !== null);
    return {
      id: item.id, createdByName: null, createdAt: '2027-01-04T19:55:00Z', nextCheckpointId: current?.stop.id ?? null,
      item: {
        ...item,
        visited: state.points.filter(({ visitedAt }) => visitedAt !== null).length,
        missed: state.points.filter(({ missedReason }) => missedReason !== null).length,
        round: { ...item.round, settled, state: isMissed ? 'Missed' : settled === state.points.length ? 'Finished' : isBegun ? 'InProgress' : item.round.state },
      },
      points: state.points.map((each) => {
        const isOpen = each === current && each.stop.inspectionId === null;
        return { ...each, stop: { ...each.stop, canOpen: isOpen, canSettle: isOpen } };
      }),
    };
  };
  const change = (checkpoint: string, stop: Partial<Point['stop']>, rest: Partial<Point> = {}) => {
    state.points = state.points.map((each) => (each.stop.id === checkpoint ? { ...each, ...rest, stop: { ...each.stop, ...stop } } : each));
  };
  const visited = { visitedAt: NOW, visitedByName: CAN.name };
  const routes: Record<string, Handler | Reply> = {
    [`GET ${one}`]: read,
    // The page of the answers at a point has its own tests. Here only the way to it counts.
    [`GET /orgs/${NORTH.id}/inspections/${POINT_WORK}`]: () => problem(404, 'not_found'),
  };
  for (const { stop: { id: checkpoint } } of POINTS) {
    const guarded = (step: () => Reply): Reply => (next()?.stop.id === checkpoint ? step() : problem(409, 'inspection_round.not_next'));
    routes[`POST ${one}/checkpoints/${checkpoint}/visit`] = (body) => guarded(() => {
      if ((body as { code: string }).code !== LABEL_CODE) {
        return problem(422, 'patrol.wrong_place');
      }

      change(checkpoint, { inspectionId: POINT_WORK, inspectionStatus: 'Open' }, visited);
      return { id: POINT_WORK };
    });
    routes[`POST ${one}/checkpoints/${checkpoint}/leave-out`] = (body) => guarded(() => {
      const { reason } = body as { reason: string };
      change(checkpoint, { outcome: 'LeftOut', outcomeReason: reason, outcomeByName: CAN.name, outcomeAt: NOW }, { missedReason: 'LeftOut' });
      return read();
    });
  }

  return {
    routes,
    /** The answers at a point are handed in, so the next one can begin. A point that was raised before stays missed. */
    handIn: (checkpoint: string, raisedAt: string | null = null) => change(
      checkpoint, { inspectionId: POINT_WORK, inspectionStatus: 'HandedIn' }, { ...visited, ...(raisedAt && { missedReason: 'NotVisited', raisedAt }) },
    ),
  };
}

/** Nobody has answered it yet. */
export const OPEN_INCIDENT: Incident = {
  id: id('41'), facilityId: SITE.id, locationId: BUILDING.id, path: [SITE.name, BUILDING.name], timeZone: ZONE, title: 'The back door was forced',
  severity: 'High', state: 'Open', occurredAt: '2027-01-04T19:40:00Z', reportedAt: '2027-01-04T19:50:00Z', reportedByName: ECE.name, holderName: ECE.name,
  firstResponseAt: null,
};
export const RESOLVED_INCIDENT: Incident = {
  ...OPEN_INCIDENT, id: id('42'), title: 'A window is broken', severity: 'Low', state: 'Resolved', locationId: null, path: [SITE.name],
  firstResponseAt: '2027-01-04T20:00:00Z', holderName: CAN.name,
};
/** It was recorded while a handover already waited. */
export const LATER_INCIDENT: Incident = { ...OPEN_INCIDENT, id: id('43'), title: 'An alarm in the cold room', severity: 'Critical' };

/** One incident with the steps of the server. */
export function incidentServer({ item = OPEN_INCIDENT, canReview = item.state === 'Resolved' }: { item?: Incident; canReview?: boolean } = {}) {
  let entries = 0;
  const response: IncidentPage['entries'][number] = { id: id('51'), kind: 'Response', text: 'The glass is swept up.', authorName: CAN.name, createdAt: NOW };
  let page: IncidentPage = {
    id: item.id, item, description: 'Somebody saw it on the way in.\nNothing is missing.', resolvedAt: item.state === 'Open' ? null : NOW, closedAt: null,
    entries: item.state === 'Open' ? [] : [response], files: [],
    notices: [{ level: 'Guards', recipients: 2, sentAt: '2027-01-04T19:50:00Z' }],
    nextNoticeAt: item.firstResponseAt ? null : '2027-01-04T20:05:00Z', canReview, version: 4,
  };
  const step = (state: Incident['state'], kind: IncidentPage['entries'][number]['kind'], text: string | null, more: Partial<IncidentPage> = {}) => {
    entries += 1;
    page = {
      ...page, ...more, nextNoticeAt: null, version: page.version + 1,
      item: { ...page.item, state, holderName: ADA, firstResponseAt: page.item.firstResponseAt ?? NOW },
      entries: [...page.entries, { id: id(`6${entries}`), kind, text, authorName: ADA, createdAt: NOW }],
    };
    return page;
  };
  const one = `${INCIDENTS}/${item.id}`;
  const textOf = (body: unknown) => (body as { text: string }).text;
  return {
    routes: {
      [`GET ${one}`]: () => page,
      [`POST ${one}/respond`]: (body) => step('Open', 'Response', textOf(body)),
      [`POST ${one}/resolve`]: (body) => step('Resolved', 'Resolution', textOf(body), { resolvedAt: NOW }),
      [`POST ${one}/review`]: (body) => {
        const { isAccepted, text } = body as Schemas['IncidentReview'];
        return isAccepted
          ? step('Closed', 'Reviewed', text, { closedAt: NOW, canReview: false })
          : step('Open', 'SentBack', text, { resolvedAt: null, canReview: false });
      },
      [`POST ${one}/files`]: () => {
        page = { ...page, files: [...page.files, { id: id('71'), file: PHOTO, addedByName: ADA, addedAt: NOW }] };
        return page;
      },
    } satisfies Record<string, Handler | Reply> as Record<string, Handler | Reply>,
  };
}

export const WAITING_HANDOVER: Handover = {
  id: id('81'), facilityId: SITE.id, facilityName: SITE.name, timeZone: ZONE, shift: 'Night', fromName: ECE.name, toName: ADA, state: 'Waiting',
  createdAt: '2027-01-05T04:00:00Z', acceptedAt: null, incidents: 2,
};
export const ACCEPTED_HANDOVER: Handover = {
  ...WAITING_HANDOVER, id: id('82'), shift: 'Evening', state: 'Accepted', acceptedAt: '2027-01-04T20:15:00Z', incidents: 1,
};

/** A handover that takes over only the incidents that are open at that moment. */
export function handoverServer({ item = WAITING_HANDOVER, mine = true }: { item?: Handover; mine?: boolean } = {}) {
  let now = item;
  let incidents: Incident[] = [OPEN_INCIDENT, RESOLVED_INCIDENT];
  const one = `${HANDOVERS}/${item.id}`;
  const read = (): Schemas['HandoverDetails'] => ({
    id: item.id, item: { ...now, incidents: incidents.length }, note: 'The gate sticks.\nLift it a little.', incidents,
    canAccept: mine && now.state === 'Waiting', canWithdraw: !mine && now.state === 'Waiting',
  });
  const routes: Record<string, Handler | Reply> = {
    [`GET ${one}`]: read,
    [`POST ${one}/accept`]: (body) => {
      const named = (body as { incidentIds: string[] }).incidentIds;
      if (incidents.length !== named.length || incidents.some((incident) => !named.includes(incident.id))) {
        return problem(409, 'security.handover_changed');
      }

      now = { ...now, state: 'Accepted', acceptedAt: NOW };
      incidents = incidents.map((incident) => ({ ...incident, holderName: now.toName }));
      return read();
    },
    [`POST ${one}/withdraw`]: () => {
      now = { ...now, state: 'Withdrawn' };
      return read();
    },
  };
  return { routes, record: (incident: Incident) => { incidents = [...incidents, incident]; } };
}

export const PRESENT_VISITOR: Visitor = {
  id: id('91'), facilityId: SITE.id, facilityName: SITE.name, timeZone: ZONE, name: 'Deniz Ak', hostName: CAN.name, arrivedAt: '2027-01-04T07:00:00Z',
  leftAt: null, clearAt: '2027-02-03T07:00:00Z',
};
export const LEFT_VISITOR: Visitor = {
  ...PRESENT_VISITOR, id: id('92'), name: 'Robin Berg', hostName: null, arrivedAt: '2027-01-04T06:00:00Z', leftAt: '2027-01-04T09:00:00Z',
};

/** The visitors of the gate, who come, leave and are deleted. */
export function visitorServer() {
  let visitors = [PRESENT_VISITOR, LEFT_VISITOR];
  const routes: Record<string, Handler | Reply> = {
    [`GET ${VISITORS}`]: () => ({ items: visitors, total: visitors.length }),
    [`POST ${VISITORS}`]: (body) => {
      const { name } = body as Schemas['NewVisitor'];
      const visitor = { ...PRESENT_VISITOR, id: id('93'), name, hostName: null };
      visitors = [visitor, ...visitors];
      return visitor;
    },
    [`POST ${VISITORS}/${PRESENT_VISITOR.id}/leave`]: () => {
      const left = { ...PRESENT_VISITOR, leftAt: NOW };
      visitors = visitors.map((one) => (one.id === left.id ? left : one));
      return left;
    },
    [`DELETE ${VISITORS}/${LEFT_VISITOR.id}`]: () => {
      visitors = visitors.filter((one) => one.id !== LEFT_VISITOR.id);
      return undefined;
    },
  };
  return routes;
}

/** Can and Ece handle incidents. Bora only receives visitors. */
export const SECURITY_PEOPLE: Schemas['SecurityPerson'][] = [
  { userId: '0199b3a0-0000-7000-8000-0000000000a1', name: ADA, handlesIncidents: true },
  { userId: id('a2'), name: 'Bora Kaya', handlesIncidents: false },
  { userId: CAN.id, name: CAN.name, handlesIncidents: true },
];

const site = { facilityId: SITE.id, facilityName: SITE.name };
export const PATROL_COUNTS: Schemas['PatrolReportRow'][] = [
  { ...site, programId: NIGHT_ROUTE.id, routeName: 'Night patrol', patrols: 7, points: 21, inTime: 15, late: 2, missed: 3 },
  { ...site, programId: paused.id, routeName: 'Weekend patrol', patrols: 1, points: 4, inTime: 0, late: 0, missed: 0 },
];
export const INCIDENT_COUNTS: Schemas['IncidentReportRow'][] = [
  { ...site, severity: 'High', incidents: 4, answered: 3, open: 1, averageMinutes: 12, longestMinutes: 30 },
  { ...site, severity: 'Low', incidents: 1, answered: 0, open: 1, averageMinutes: null, longestMinutes: null },
];

/** Answers for the pages of physical security, as they read them. */
export const onSecurity = (api: FakeApi): FakeApi => api.on({
  [`GET ${PATROL_ROUTES}`]: () => ({
    items: [{ id: NIGHT_ROUTE.id, program: NIGHT_ROUTE.program.item, shift: 'Night' }, { id: paused.id, program: paused, shift: 'Day' }], total: 60,
  }),
  [`GET ${PATROL_ROUTES}/${NIGHT_ROUTE.id}`]: () => NIGHT_ROUTE,
  [`GET ${PATROLS}`]: () => ({ items: [WAITING_PATROL, MISSED_PATROL], total: 60 }),
  [`GET ${INCIDENTS}`]: () => ({ items: [OPEN_INCIDENT, RESOLVED_INCIDENT], total: 60 }),
  [`GET ${HANDOVERS}`]: () => ({ items: [WAITING_HANDOVER, ACCEPTED_HANDOVER], total: 60 }),
  [`GET ${PEOPLE}`]: () => SECURITY_PEOPLE,
  [`GET ${PATROL_REPORT}`]: () => PATROL_COUNTS,
  [`GET ${INCIDENT_REPORT}`]: () => INCIDENT_COUNTS,
  ...patrolServer().routes,
  ...patrolServer({ item: MISSED_PATROL }).routes,
  ...incidentServer().routes,
  ...incidentServer({ item: RESOLVED_INCIDENT }).routes,
  ...handoverServer().routes,
  ...handoverServer({ item: ACCEPTED_HANDOVER }).routes,
  ...visitorServer(),
});

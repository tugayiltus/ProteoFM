import { weekFrom } from '../src/features/maintenance/days';
import { EMPTY_OVERVIEW, NO_FIGURES } from './overview';
import { NORTH, SOUTH } from './people';
import { NOT_OFFERED } from './trial';
import { NO_WORK } from './workBoard';

/** What a request gets back: a body for status 200, or a complete response. Undefined means "no content". */
export type Reply = object | undefined;
export type Handler = (body: unknown, path: string, query?: URLSearchParams) => Reply | Promise<Reply>;
export interface Call { route: string; query: string; body: unknown; headers: Headers }

const API = '/api/v1';

export const problem = (status: number, code: string, more: object = {}, headers: Record<string, string> = {}) =>
  Response.json({ status, code, ...more }, { status, headers });

/** The sample risks need this file, so this stands here. */
const HEALTH_UNKNOWN = {
  asset: { id: '0199b3a0-0000-7000-8000-000000009401', code: 'P-1', name: 'Pump' }, state: 'Unknown', confidence: 'Insufficient',
  assessedAt: '2026-12-30T10:00:00Z', lastValueAt: null, method: 'comparison_with_own_past', methodVersion: 1, basis: [], risks: [],
};

/** What a server answers when nobody wrote a field rule, no place has a center, no work needs a last control, support or a permit, none went to a
 * vendor, no template gave materials, no piece has a number, no source sends to a meter, nothing has cost anything, translation has nothing to say, no operation view is offered,
 * nobody accepted a note, no work is written down, no critical asset stands still, and nobody knows how an asset is or plans its maintenance. */
const WITHOUT_RULES: readonly [RegExp, Reply][] = [
  [/^GET \/orgs\/[^/]+\/field-rules\/(conflicts|creation)$/, []],
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/field-conditions$/, []],
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/last-controls$/, []],
  // Hardly any work begins with a recording.
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/transcript$/, undefined],
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/support-requests$/, []],
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/vendor-jobs$/, []],
  [
    /^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/materials$/,
    {
      isEnough: true, requiresParts: false, parts: [], expectedCost: null, currency: null, procedureId: null, document: null, vendor: null,
      canRequestPurchase: false, followUp: null,
    },
  ],
  [/^GET \/orgs\/[^/]+\/assets\/[^/]+\/manuals$/, { manufacturer: null, model: null, reason: 'manual.asset_without_model', manuals: [] }],
  [/^GET \/orgs\/[^/]+\/procedures\/[^/]+\/manual-sources$/, { version: 1, needsReview: false, manuals: [], steps: [] }],
  [/^GET \/orgs\/[^/]+\/stock\/serials$/, { items: [], total: 0 }],
  [/^GET \/orgs\/[^/]+\/channels$/, { items: [], total: 0 }],
  [/^GET \/orgs\/[^/]+\/costs$/, { items: [], total: 0, isWithoutLabour: false }],
  [/^GET \/orgs\/[^/]+\/costs\/summary$/, { totals: [], uncountedMinutes: 0, unpricedMovements: 0, isWithoutLabour: false }],
  [
    /^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/permits$/,
    { needs: [], lifted: [], permits: [], canRequest: false, canRequire: false, canLift: false },
  ],
  [/^GET \/orgs\/[^/]+\/(locations|assets)\/[^/]+\/center$/, { latitude: null, longitude: null, version: 0 }],
  [/^POST \/orgs\/[^/]+\/translations\/read$/, []],
  [/^GET \/orgs\/[^/]+\/reports\/operations$/, []],
  // The question by which a page finds out whether explanations are on. They are off at first.
  [/^GET \/orgs\/[^/]+\/insights\/offer$/, { isOffered: false }],
  [/^GET \/orgs\/[^/]+\/insights\/notes$/, []],
  [/^GET \/orgs\/[^/]+\/work-orders$/, { items: [], total: 0 }],
  [/^GET \/orgs\/[^/]+\/assets\/critical$/, { items: [], total: 0 }],
  [/^GET \/orgs\/[^/]+\/assets\/[^/]+\/health$/, HEALTH_UNKNOWN],
  [/^GET \/orgs\/[^/]+\/assets\/[^/]+\/maintenance$/, { lastDoneAt: null, nextDueAt: null, plans: [] }],
];

/** Answers like the server, for unit tests and for browser tests. A call without a handler is an error. */
export class FakeApi {
  readonly calls: Call[] = [];
  private tokens = 0;
  private readonly routes = new Map<string, Handler>();

  constructor(routes: Record<string, Handler | Reply> = {}) {
    this.on({
      'GET /antiforgery': () => ({ token: `token-${++this.tokens}` }),
      'GET /me': () => problem(401, 'auth.required'),
      // The defaults of an installation: nobody opens an organization, and the tour of an older one is closed.
      'GET /registration': () => ({ isOpen: false }),
      [`GET /orgs/${NORTH.id}/settings/setup-tour`]: () => ({ isOpen: false, steps: [] }),
      [`GET /orgs/${NORTH.id}/join-links/mail-limit`]: () => ({ isReached: false }),
      // A person who has chosen nothing sees dates as the language writes them.
      [`GET /orgs/${NORTH.id}/user-preferences`]: () => ({ dateFormat: 'Language', weekStart: 'Language' }),
      // The list of work asks for both: the person keeps no filter, and nothing is due in the week.
      [`GET /orgs/${NORTH.id}/saved-filters`]: () => ({ items: [], total: 0 }),
      [`GET /orgs/${NORTH.id}/work-orders/week`]: (_body, _path, query) => (
        weekFrom(query?.get('from') ?? '').map((date) => ({ date, due: 0, completed: 0 }))
      ),
      [`GET /orgs/${NORTH.id}/work-orders`]: () => ({ items: [], total: 0 }),
      [`GET /orgs/${NORTH.id}/work-orders/summary`]: () => NO_FIGURES,
      [`GET /orgs/${NORTH.id}/dashboard/overview`]: () => EMPTY_OVERVIEW,
      [`GET /orgs/${NORTH.id}/reports/work-distribution`]: () => NO_WORK,
      [`GET /orgs/${NORTH.id}/support-requests`]: () => ({ items: [], total: 0 }),
      // An installation sends no text messages until its operator turns them on.
      'GET /profile/phone': () => ({ isAvailable: false, number: null, isConfirmed: false }),
      [`GET /orgs/${NORTH.id}/invitations/options`]: () => ({ byPhone: false }),
      // An installation offers no trial until its operator turns it on.
      [`GET /orgs/${NORTH.id}/entitlement`]: NOT_OFFERED,
      [`GET /orgs/${SOUTH.id}/entitlement`]: NOT_OFFERED,
      // Without a published service the portal keeps its simple form.
      [`GET /orgs/${NORTH.id}/request-catalog`]: () => ({ categories: [], services: { items: [], total: 0 } }),
      ...routes,
    });
  }

  on(routes: Record<string, Handler | Reply>) {
    for (const [route, answer] of Object.entries(routes)) {
      this.routes.set(route, typeof answer === 'function' ? answer as Handler : () => answer);
    }
    return this;
  }

  /** The bodies that a route has received. */
  sent(route: string) {
    return this.calls.filter((call) => call.route === route).map((call) => call.body);
  }

  /** The query strings that a route has received. */
  asked(route: string) {
    return this.calls.filter((call) => call.route === route).map((call) => call.query);
  }

  handle = async (input: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
    const request = new Request(input, init);
    const url = new URL(request.url);
    const path = url.pathname.replace(API, '');
    const route = `${request.method} ${path}`;
    const text = await request.text();
    const type = request.headers.get('Content-Type');
    // A file is sent as it is. Its text and type are enough to recognize it. WebKit does not tell a test the text of a file.
    const isFile = type !== null && type !== 'application/json';
    const body: unknown = isFile ? { type, text } : text === '' ? undefined : JSON.parse(text);
    this.calls.push({ route, query: url.search.slice(1), body, headers: request.headers });
    const usual = WITHOUT_RULES.find(([pattern]) => pattern.test(route));
    const handler = this.routes.get(route) ?? (usual && (() => usual[1]));
    if (!handler) {
      throw new Error(`The test has no answer for ${route}`);
    }

    const answer = await handler(body, path, url.searchParams);
    if (answer instanceof Response) {
      return answer.clone();
    }

    return answer === undefined ? new Response(null, { status: 204 }) : Response.json(answer);
  };
}

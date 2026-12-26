import { NORTH } from './people';

/** What a request gets back: a body for status 200, or a complete response. Undefined means "no content". */
export type Reply = object | undefined;
export type Handler = (body: unknown, path: string, query?: URLSearchParams) => Reply | Promise<Reply>;
export interface Call { route: string; query: string; body: unknown; headers: Headers }

const API = '/api/v1';

export const problem = (status: number, code: string, more: object = {}, headers: Record<string, string> = {}) =>
  Response.json({ status, code, ...more }, { status, headers });

/** What a server answers when nobody wrote a field rule and no place has a center. */
const WITHOUT_FIELD_RULES: readonly [RegExp, Reply][] = [
  [/^GET \/orgs\/[^/]+\/field-rules\/(conflicts|creation)$/, []],
  [/^GET \/orgs\/[^/]+\/work-orders\/[^/]+\/field-conditions$/, []],
  [/^GET \/orgs\/[^/]+\/(locations|assets)\/[^/]+\/center$/, { latitude: null, longitude: null, version: 0 }],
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
      // An installation sends no text messages until its operator turns them on.
      'GET /profile/phone': () => ({ isAvailable: false, number: null, isConfirmed: false }),
      [`GET /orgs/${NORTH.id}/invitations/options`]: () => ({ byPhone: false }),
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
    // A file is sent as it is. Its text and type are enough to recognize it.
    const body: unknown = text === '' ? undefined : type === 'application/json' ? JSON.parse(text) : { type, text };
    this.calls.push({ route, query: url.search.slice(1), body, headers: request.headers });
    const usual = WITHOUT_FIELD_RULES.find(([pattern]) => pattern.test(route))?.[1];
    const handler = this.routes.get(route) ?? (usual && (() => usual));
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

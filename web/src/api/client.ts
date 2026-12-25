import createClient from 'openapi-fetch';
import type { paths } from './schema';

const TOKEN_HEADER = 'X-CSRF-TOKEN';
const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS']);
const FIRST_SERVER_ERROR = 500;

/** A refused or failed request. The code is stable, and the texts of the app are looked up with it. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    readonly fields: Readonly<Record<string, readonly string[]>> = {},
    readonly retryAfter?: number,
    options?: ErrorOptions,
  ) {
    super(`${status} ${code}`, options);
    this.name = 'ApiError';
  }
}

let token: Promise<string> | undefined;

/** The token belongs to the person who is signed in, so it is useless after a change of the session. */
export function forgetToken() {
  token = undefined;
}

async function readToken() {
  const { token: value } = await unwrap(api.GET('/api/v1/antiforgery'));
  return value;
}

async function sendWithToken(request: Request) {
  token ??= readToken();
  try {
    request.headers.set(TOKEN_HEADER, await token);
  } catch (error) {
    forgetToken();
    throw error;
  }

  return fetch(request);
}

async function send(request: Request) {
  if (SAFE_METHODS.has(request.method)) {
    return fetch(request);
  }

  const again = request.clone();
  const response = await sendWithToken(request);
  if (response.ok || (await readProblem(response.clone())).code !== 'antiforgery.invalid') {
    return response;
  }

  forgetToken();
  return sendWithToken(again);
}

export const api = createClient<paths>({ baseUrl: globalThis.location?.origin ?? '', fetch: send });

interface Result<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

/** Turns the result of a call into its data, or throws an ApiError. */
export async function unwrap<T>(call: Promise<Result<T>>): Promise<T> {
  let result: Result<T>;
  try {
    result = await call;
  } catch (error) {
    throw error instanceof ApiError ? error : new ApiError(0, 'network', {}, undefined, { cause: error });
  }

  if (!result.response.ok) {
    throw toApiError(result.response, result.error);
  }

  return result.data as T;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function toApiError(response: Response, body: unknown) {
  const problem = isRecord(body) ? body : {};
  const wait = Number.parseInt(response.headers.get('Retry-After') ?? '', 10);
  return new ApiError(
    response.status,
    typeof problem.code === 'string'
      ? problem.code
      : response.status >= FIRST_SERVER_ERROR ? 'server.error' : 'request.rejected',
    isRecord(problem.errors) ? (problem.errors as Record<string, string[]>) : {},
    Number.isNaN(wait) ? undefined : wait,
  );
}

async function readProblem(response: Response) {
  const text = await response.text();
  let body: unknown;
  try {
    body = JSON.parse(text);
  } catch {
    // A gateway answers with a page instead of a problem. The status is all there is to know then.
    body = undefined;
  }

  return toApiError(response, body);
}

/** So many records does the server give at most in one answer. */
const LARGEST_PAGE = 100;

/** Reads a list to its end, for a choice that must offer every record. */
export async function readAll<T>(read: (page: { page: number; pageSize: number }) => Promise<{ items: T[]; total: number }>): Promise<T[]> {
  const all: T[] = [];
  for (let page = 1; ; page++) {
    const { items, total } = await read({ page, pageSize: LARGEST_PAGE });
    all.push(...items);
    if (items.length === 0 || all.length >= total) {
      return all;
    }
  }
}

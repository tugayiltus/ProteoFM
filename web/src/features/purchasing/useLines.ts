import { useState } from 'react';
import { ApiError } from '../../api/client';
import { PRICE_NUMBERS } from './price';

/** The server writes `lines[0].packPrice`, and `bins[0].quantity` for a list of stock. A price as a whole is missing where its amount is. */
const LINE_FIELD = /^(?:lines|bins)\[(\d+)\]\.(\w+)$/;
const NUMBERS: readonly string[] = ['quantity', ...PRICE_NUMBERS];

/** The names of the fields that stand for something else in the request. */
const FORM_NAMES: Record<string, string> = { price: 'packPrice', quoteLineId: 'source' };
const nameOf = (field: string) => FORM_NAMES[field] ?? field;

/** Puts the answer of the server beside the lines as the form knows them. */
function named(lines: readonly string[], fields: ApiError['fields']) {
  return Object.fromEntries(Object.entries(fields).map(([name, codes]) => {
    const [, index, field] = LINE_FIELD.exec(name) ?? [];
    const line = index === undefined ? undefined : lines[Number(index)];
    if (line === undefined || field === undefined) {
      return [name, codes];
    }

    // The general text for this code speaks of a list.
    const own = nameOf(field);
    return [`${line}.${own}`, NUMBERS.includes(own) ? codes.map((code) => (code === 'not_supported' ? 'invalid' : code)) : codes];
  }));
}

/** Sends a request and puts what the server refuses beside the lines. They stand in the order in which the request names them. */
export async function sendLines(lines: readonly string[], request: () => Promise<unknown>) {
  try {
    await request();
  } catch (error) {
    throw error instanceof ApiError && Object.keys(error.fields).some((name) => LINE_FIELD.test(name))
      ? new ApiError(error.status, error.code, named(lines, error.fields), error.retryAfter, { cause: error })
      : error;
  }
}

/** The lines of a form. Each one keeps its own name, so that taking one away moves no value and no error to another line. */
export function useLines(count: number) {
  const [{ lines }, setLines] = useState(() => ({ lines: Array.from({ length: count }, (_, index) => `line${index}`), next: count }));
  return {
    lines,
    /** Adds an empty line and gives its name. */
    add: () => setLines((now) => ({ lines: [...now.lines, `line${now.next}`], next: now.next + 1 })),
    remove: (line: string) => setLines((now) => ({ ...now, lines: now.lines.filter((other) => other !== line) })),
    send: (request: () => Promise<unknown>) => sendLines(lines, request),
  };
}

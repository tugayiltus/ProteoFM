import { ApiError } from './client';

const KEY_HEADER = 'Idempotency-Key';
const REPLAYED = 'idempotency.replayed';

/** The keys of changes whose answer has not arrived yet, found by what was sent. */
const openKeys = new Map<string, string>();

/**
 * Sends a change so that it counts once, however often the person tries.
 * The same content keeps its key until the server has confirmed it. After a lost connection the next try is then the same request,
 * and the server says so when the first one had arrived. That answer means that the change is saved.
 */
export async function sendOnce(content: readonly unknown[], send: (headers: Record<string, string>) => Promise<unknown>): Promise<void> {
  const name = JSON.stringify(content);
  const key = openKeys.get(name) ?? crypto.randomUUID();
  openKeys.set(name, key);
  try {
    await send({ [KEY_HEADER]: key });
  } catch (error) {
    if (!(error instanceof ApiError && error.code === REPLAYED)) {
      throw error;
    }
  }

  openKeys.delete(name);
}

/** Sends a change once and hands out its answer. A repeated change answers without the record. */
export async function sendForAnswer<T>(content: readonly unknown[], send: (headers: Record<string, string>) => Promise<T>): Promise<T | null> {
  const answers: T[] = [];
  await sendOnce(content, async (headers) => {
    answers.push(await send(headers));
  });
  return answers[0] ?? null;
}

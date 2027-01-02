import { ApiError } from '../api/client';

/** Gives a refused field a code that says what is wrong with it. The general text of the server would speak of a list. */
export async function explained<T>(names: readonly string[], code: string, send: () => Promise<T>): Promise<T> {
  try {
    return await send();
  } catch (error) {
    const found = error instanceof ApiError ? names.filter((name) => error.fields[name]?.includes('not_supported')) : [];
    throw found.length > 0 && error instanceof ApiError
      ? new ApiError(error.status, error.code, { ...error.fields, ...Object.fromEntries(found.map((name) => [name, [code]])) })
      : error;
  }
}

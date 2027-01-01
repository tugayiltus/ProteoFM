import type { UseQueryResult } from '@tanstack/react-query';
import { useState } from 'react';

/**
 * What a form starts with. A newer version of the server must not throw away what was typed, so it waits until the form takes it,
 * or until the person has answered the question.
 */
export function useKeptStart<T extends object>({ data, refetch }: Pick<UseQueryResult<T>, 'data' | 'refetch'>) {
  const [start, setStart] = useState(data);
  if (!start && data) {
    setStart(data);
  }

  return { start, take: setStart, reload: async () => setStart((await refetch()).data) };
}

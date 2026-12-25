import { skipToken, useQuery, useQueryClient } from '@tanstack/react-query';

/**
 * Something that must outlive the part of the page that made it, such as a text of a closed dialog.
 * It lives beside the answers of the server, so signing out throws it away.
 */
export function useKept<T>(...name: readonly string[]): [T | null, (value: T | null) => void] {
  const client = useQueryClient();
  const queryKey = ['kept', ...name];
  const { data = null } = useQuery<T | null>({ queryKey, queryFn: skipToken, gcTime: Infinity });
  return [data, (value) => client.setQueryData<T | null>(queryKey, value)];
}

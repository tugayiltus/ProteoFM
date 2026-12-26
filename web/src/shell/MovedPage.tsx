import { generatePath, Navigate, useLocation, useParams } from 'react-router';

/**
 * Leads an old address to the page that took its place. The query and the part after the # go along, and the new
 * address replaces the old one in the history. The target comes from the table in the code, never from the address.
 */
export function MovedPage({ to }: { to: string }) {
  const params = useParams();
  const { search, hash } = useLocation();
  return <Navigate replace to={{ pathname: generatePath(to, params), search, hash }} />;
}

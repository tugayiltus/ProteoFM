/** An address inside the app from a link that anybody could have written. Everything else leads to the overview. */
export function safePath(wanted: string | null): string {
  if (wanted === null || !URL.canParse(wanted, window.location.origin)) {
    return '/';
  }

  const { origin, pathname, search, hash } = new URL(wanted, window.location.origin);
  const isPage = origin === window.location.origin && !pathname.startsWith('//') && !pathname.startsWith('/api/');
  return isPage ? pathname + search + hash : '/';
}

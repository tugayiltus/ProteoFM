import { currentPath } from '../../oldAddresses';

const ACCEPT = '/invitations/accept';

/** Reads the code after the #, the part of an address that browsers never send to a server. */
export const readCode = (hash: string) => new URLSearchParams(hash.slice(1)).get('code') ?? undefined;

/** Where an invitation is accepted. The code stays behind the #. */
export const acceptPath = (code: string) => `${ACCEPT}#code=${encodeURIComponent(code)}`;

/** The sign-in that leads back to the invitation. The sign-in page hands over what stands behind the #. */
export const signInPath = (code: string) => `/sign-in?next=${encodeURIComponent(ACCEPT)}#code=${encodeURIComponent(code)}`;

/** The code of a link that a person has pasted. */
export function codeOfLink(link: string): string | undefined {
  if (!URL.canParse(link.trim())) {
    return undefined;
  }

  const { pathname, hash } = new URL(link.trim());
  return currentPath(pathname) === ACCEPT ? readCode(hash) : undefined;
}

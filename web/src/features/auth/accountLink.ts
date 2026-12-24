export interface AccountLink { organization: string; userId: string; token: string }

/** Reads the part of a mailed link after the #, which browsers never send to a server. */
export function readAccountLink(hash: string): AccountLink | undefined {
  const values = new URLSearchParams(hash.slice(1));
  const organization = values.get('organization');
  const userId = values.get('user');
  const token = values.get('token');
  return organization && userId && token ? { organization, userId, token } : undefined;
}

export const signInTo = (organization: string) => `/sign-in?organization=${encodeURIComponent(organization)}`;

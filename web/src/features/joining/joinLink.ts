const JOIN = '/join';

/** The sign-in that leads back to the link. The code stays behind the #, where no server sees it. */
export const signInPath = (code: string) => `/sign-in?next=${encodeURIComponent(JOIN)}#code=${encodeURIComponent(code)}`;

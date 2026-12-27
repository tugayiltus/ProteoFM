export const VENDOR_HOME = '/vendor/jobs';

export const ORGANIZATIONS = '/organizations/select';

/** What an outside person may open besides the own jobs: only what belongs to the own account. */
const OWN_ADDRESSES = ['/profile', '/profile/security', '/profile/data', ORGANIZATIONS];

export const isVendorAddress = (pathname: string) =>
  pathname === VENDOR_HOME || pathname.startsWith(`${VENDOR_HOME}/`) || OWN_ADDRESSES.includes(pathname);

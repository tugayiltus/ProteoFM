export const VENDOR_HOME = '/vendor/jobs';

export const VENDOR_ORDERS = '/vendor/orders';

export const ORGANIZATIONS = '/organizations/select';

/** What an outside person may open besides the own jobs and orders: only what belongs to the own account. */
const OWN_ADDRESSES = ['/profile', '/profile/security', '/profile/data', ORGANIZATIONS];

export const isVendorAddress = (pathname: string) =>
  [VENDOR_HOME, VENDOR_ORDERS].some((address) => pathname === address || pathname.startsWith(`${address}/`)) || OWN_ADDRESSES.includes(pathname);

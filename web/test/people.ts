import type { components } from '../src/api/schema';

type Account = components['schemas']['Account'];

const NORTH = { id: '0199b3a0-0000-7000-8000-000000000001', slug: 'north', name: 'North Campus', defaultLocale: 'en', timeZone: 'Europe/Istanbul' };
const SOUTH = { id: '0199b3a0-0000-7000-8000-000000000002', slug: 'south', name: 'South Clinic', defaultLocale: 'de', timeZone: 'Europe/Berlin' };

/** A signed-in person of the synthetic organization "North Campus". */
export function account(more: Partial<Account> = {}): Account {
  return {
    user: { id: '0199b3a0-0000-7000-8000-0000000000a1', displayName: 'Ada Yılmaz', email: 'ada@north.test', locale: null, timeZone: null },
    organization: NORTH,
    organizations: [NORTH],
    permissions: [],
    provider: null,
    logoId: null,
    vendorId: null,
    ...more,
  };
}

/** The rights that the pages of an administrator ask for, in every site. */
export const WHOLE_ORGANIZATION: Account['permissions'] = ([
  'ManageOrgSettings', 'ViewLocations', 'ManageLocations', 'ViewMembers', 'ManageMembers', 'AssignRoles', 'ManagePersonalData', 'ViewTeams', 'ManageTeams',
  'ViewAssets', 'ManageAssets', 'ManageLabels', 'ManageCategories', 'CreateRequests', 'ViewWorkOrders', 'ManageWorkOrders', 'ImportData', 'ManageSla',
  'ViewVendors', 'ManageVendors',
] as const)
  .map((permission) => ({ permission, facilityIds: null }));

export const administrator = (more: Partial<Account> = {}) =>
  account({ permissions: [{ permission: 'ManageOrgSettings', facilityIds: null }], ...more });

export const memberOfTwo = (more: Partial<Account> = {}) => account({ organizations: [NORTH, SOUTH], ...more });
export { NORTH, SOUTH };

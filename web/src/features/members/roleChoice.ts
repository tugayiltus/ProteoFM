import { SITE_ROLES, type Grant, type SiteRole } from './members';

/** Roles as a form shows them: the role for the whole organization, and the sites of every other role. */
export interface RoleChoice { isAdministrator: boolean; sites: Record<SiteRole, readonly string[]> }

const sitesOf = (grants: readonly Grant[], role: SiteRole) =>
  grants.flatMap((grant) => (grant.role === role && grant.facilityId !== null ? [grant.facilityId] : []));

export const choiceOf = (grants: readonly Grant[]): RoleChoice => ({
  isAdministrator: grants.some(({ role }) => role === 'OrgAdmin'),
  sites: {
    FacilityAdmin: sitesOf(grants, 'FacilityAdmin'),
    Planner: sitesOf(grants, 'Planner'),
    Technician: sitesOf(grants, 'Technician'),
    SecurityGuard: sitesOf(grants, 'SecurityGuard'),
    StoreKeeper: sitesOf(grants, 'StoreKeeper'),
    Purchaser: sitesOf(grants, 'Purchaser'),
    Requester: sitesOf(grants, 'Requester'),
  },
});

export const grantsOf = ({ isAdministrator, sites }: RoleChoice): Grant[] => [
  ...(isAdministrator ? [{ role: 'OrgAdmin' as const, facilityId: null }] : []),
  ...SITE_ROLES.flatMap((role) => sites[role].map((facilityId) => ({ role, facilityId }))),
];

const isSame = (one: readonly string[], other: readonly string[]) =>
  one.length === other.length && one.every((id) => other.includes(id));

export const isSameChoice = (one: RoleChoice, other: RoleChoice) =>
  one.isAdministrator === other.isAdministrator && SITE_ROLES.every((role) => isSame(one.sites[role], other.sites[role]));

import type { components } from '../src/api/schema';
import { OTHER_SITE, SITE } from './locations';
import { INSPECTION, NO_LONGER_USED } from './workCatalog';

export type MemberItem = components['schemas']['MemberItem'];
type MemberWorkTypes = components['schemas']['MemberWorkTypes'] & { isOwn: boolean };

const id = (last: number) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const ADA: MemberItem = {
  id: id(81), userId: id(82), displayName: 'Ada Yılmaz', email: 'ada@north.test', isActive: true, isEmergencyAdmin: true, version: 1,
  grants: [{ role: 'OrgAdmin', facilityId: null }],
};
export const BORA: MemberItem = {
  id: id(83), userId: id(84), displayName: 'Bora Kaya', email: 'bora@north.test', isActive: true, isEmergencyAdmin: false, version: 4,
  grants: [{ role: 'Planner', facilityId: SITE.id }, { role: 'Technician', facilityId: OTHER_SITE.id }],
};
export const CEM: MemberItem = {
  id: id(85), userId: id(86), displayName: 'Cem Aksoy', email: 'cem@north.test', isActive: false, isEmergencyAdmin: false, version: 2, grants: [],
};
export const MEMBERS = [ADA, BORA, CEM];

const typeOf = ({ id: typeId, key, name }: components['schemas']['WorkTypeItem']) => ({ id: typeId, key, name });

/** One person without a limit, and one who is limited to a kind of work in use and to one out of use. */
export const LIMITED_MEMBERS: [MemberWorkTypes, MemberWorkTypes] = [
  { id: ADA.id, displayName: ADA.displayName, email: ADA.email, isActive: true, version: 1, workTypes: [], isOwn: false },
  { id: BORA.id, displayName: BORA.displayName, email: BORA.email, isActive: true, version: 4, workTypes: [typeOf(INSPECTION), typeOf(NO_LONGER_USED)], isOwn: false },
];

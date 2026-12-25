import type { components } from '../src/api/schema';
import { OTHER_SITE, SITE } from './locations';

export type MemberItem = components['schemas']['MemberItem'];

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

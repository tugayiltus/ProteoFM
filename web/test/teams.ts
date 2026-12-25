import type { components } from '../src/api/schema';
import { OTHER_SITE, SITE } from './locations';
import { ADA, BORA, CEM, type MemberItem } from './members';

export type DepartmentItem = components['schemas']['DepartmentItem'];
export type TeamItem = components['schemas']['TeamItem'];

const id = (last: number) => `0199b3a0-0000-7000-8000-0000000000${last}`;
const person = ({ id: member, displayName, isActive }: MemberItem) => ({ id: member, name: displayName, isActive });

export const OPERATIONS: DepartmentItem = {
  id: id(91), parentId: null, path: [], code: 'OPS', name: 'Operations', manager: person(ADA), members: [person(ADA), person(BORA)],
  activeBelow: 1, isActive: true, version: 3,
};
export const ELECTRIC: DepartmentItem = {
  id: id(92), parentId: OPERATIONS.id, path: ['Operations'], code: 'EL', name: 'Electric', manager: null, members: [],
  activeBelow: 0, isActive: true, version: 1,
};
export const ARCHIVE: DepartmentItem = { ...ELECTRIC, id: id(93), code: 'ARC', name: 'Archive', isActive: false, version: 2 };
export const DEPARTMENTS = [OPERATIONS, ELECTRIC, ARCHIVE];

export const NIGHT: TeamItem = {
  id: id(95), facilityId: SITE.id, name: 'Night shift', leaderId: BORA.id, members: [person(BORA), person(CEM)], isActive: true, version: 5,
};
export const LIFTS: TeamItem = { id: id(96), facilityId: OTHER_SITE.id, name: 'Lifts', leaderId: null, members: [], isActive: false, version: 2 };
export const TEAMS = [NIGHT, LIFTS];

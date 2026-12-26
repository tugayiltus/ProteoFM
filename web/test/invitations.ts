import type { components } from '../src/api/schema';
import { OTHER_SITE, SITE } from './locations';

type InvitationItem = components['schemas']['InvitationItem'];

const id = (last: number) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const CODE = '0F'.repeat(32);

export const DENIZ: InvitationItem = {
  id: id(91), email: 'deniz@north.test', status: 'Pending', createdAt: '2026-12-20T09:00:00Z', expiresAt: '2026-12-27T09:00:00Z',
  invitedBy: 'Ada Yılmaz', version: 3, grants: [{ role: 'Planner', facilityId: SITE.id }, { role: 'Technician', facilityId: OTHER_SITE.id }], phone: null,
};
export const EFE: InvitationItem = { ...DENIZ, id: id(92), email: 'efe@north.test', status: 'Accepted', version: 2 };
export const FILIZ: InvitationItem = {
  ...DENIZ, id: id(93), email: 'filiz@north.test', status: 'Expired', version: 1, grants: [{ role: 'OrgAdmin', facilityId: null }],
};
export const PHONE = '+442079460001';
/** Invited by phone, and has not named an address yet. */
export const BY_PHONE: InvitationItem = { ...DENIZ, id: id(94), email: '', phone: PHONE };
export const INVITATIONS = [DENIZ, EFE, FILIZ, BY_PHONE];

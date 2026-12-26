import type { components } from '../src/api/schema';
import { OTHER_SITE, SITE } from './locations';

type JoinLinkItem = components['schemas']['JoinLinkItem'];
type JoinRequestItem = components['schemas']['JoinRequestItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const LINK_CODE = '1A'.repeat(32);
export const PROOF_CODE = '2B'.repeat(32);

export const GUL: JoinRequestItem = {
  id: id('a1'), email: 'gul@mail.test', displayName: 'Gül Kaya', facilityId: SITE.id, role: 'Technician', status: 'Pending',
  createdAt: '2026-12-24T09:00:00Z', version: 1, phone: '+442079460002',
};
export const HAKAN: JoinRequestItem = {
  ...GUL, id: id('a2'), email: 'hakan@mail.test', displayName: 'Hakan Er', phone: null, role: 'Requester', status: 'Approved', version: 2,
};
export const REQUESTS = [GUL, HAKAN];

export const OPEN_LINK: JoinLinkItem = {
  id: id('b1'), facilityId: SITE.id, role: 'Technician', status: 'Active', createdAt: '2026-12-20T09:00:00Z',
  expiresAt: '2026-12-27T09:00:00Z', uses: 2, maxUses: 20, version: 3,
};
export const FULL_LINK: JoinLinkItem = { ...OPEN_LINK, id: id('b2'), facilityId: OTHER_SITE.id, role: 'Requester', status: 'Full', uses: 20 };
export const LINKS = [OPEN_LINK, FULL_LINK];

export const CREATED = {
  link: OPEN_LINK,
  address: `https://fm.test/join#code=${LINK_CODE}`,
  qrCode: '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2 2"><rect width="2" height="2" fill="#fff"/><path d="M0 0h1v1H0z"/></svg>',
};

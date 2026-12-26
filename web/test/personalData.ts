import type { components } from '../src/api/schema';

type OwnRequest = components['schemas']['OwnPersonalDataRequest'];
type DataRequest = components['schemas']['PersonalDataRequestItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

const PENDING: OwnRequest['fields'] = [
  { field: 'Profile', state: 'Pending', reason: 'StillMember' },
  { field: 'Copies', state: 'Pending', reason: 'StillMember' },
  { field: 'Account', state: 'Pending', reason: 'AccountInUse' },
  { field: 'WorkHistory', state: 'Kept', reason: 'WorkEvidence' },
  { field: 'AuditTrail', state: 'Kept', reason: 'Traceability' },
];

export const OWN_OPEN: OwnRequest = {
  id: id('c1'), kind: 'Correction', details: 'My phone number is wrong.', organizationName: 'North Campus', isOwnOrganization: true,
  status: 'Open', createdAt: '2026-12-25T09:00:00Z', decidedAt: null, reason: null, clearedAt: null, fields: [],
};
export const OWN_APPROVED: OwnRequest = {
  ...OWN_OPEN, id: id('c2'), kind: 'Deletion', details: null, status: 'Approved', decidedAt: '2026-12-26T09:00:00Z',
  reason: 'We clear it when you leave.', fields: PENDING,
};
export const OWN_REQUESTS = [OWN_OPEN, OWN_APPROVED];

export const GONE: DataRequest = {
  id: id('d1'), kind: 'Deletion', details: null, displayName: 'Deniz Ak', email: 'deniz@mail.test', isMember: false, isOwn: false,
  confirmation: 'Password', status: 'Open', createdAt: '2026-12-25T09:00:00Z', decidedAt: null, decidedByName: null, reason: null,
  clearedAt: null, fields: [], version: 1,
};
export const STAYING: DataRequest = { ...GONE, id: id('d2'), displayName: 'Ece Tan', email: 'ece@mail.test', isMember: true, version: 4 };
export const WRONG_NAME: DataRequest = {
  ...STAYING, id: id('d3'), kind: 'Correction', details: 'My name is Mira Su.', displayName: 'Mira So', email: 'mira@mail.test',
  confirmation: 'ProviderSignIn', version: 1,
};
export const MINE: DataRequest = { ...STAYING, id: id('d4'), displayName: 'Ada Yılmaz', email: 'ada@north.test', isOwn: true };
export const CLEARED: DataRequest = {
  ...GONE, id: id('d5'), displayName: '#000000d5', email: null, status: 'Approved', decidedAt: '2026-12-26T09:00:00Z',
  decidedByName: 'Bora Kara', reason: 'Nothing speaks against it.', clearedAt: '2026-12-26T09:00:00Z', version: 2,
  fields: [
    { field: 'Profile', state: 'Cleared', reason: null },
    { field: 'Copies', state: 'Cleared', reason: null },
    { field: 'Account', state: 'Pending', reason: 'AccountInUse' },
    { field: 'WorkHistory', state: 'Kept', reason: 'WorkEvidence' },
    { field: 'AuditTrail', state: 'Kept', reason: 'Traceability' },
  ],
};
export const DATA_REQUESTS = [GONE, STAYING, WRONG_NAME, MINE, CLEARED];

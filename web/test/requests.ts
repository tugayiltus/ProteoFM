import type { components } from '../src/api/schema';
import { BOOSTER } from './assets';
import { SITE } from './locations';
import { SERVICE_REQUEST, WATER } from './workCatalog';

type PortalRequest = components['schemas']['PortalRequest'];
type PortalRequestItem = components['schemas']['PortalRequestItem'];
type ApprovalItem = components['schemas']['ApprovalItem'];
type RequestAsset = components['schemas']['RequestAsset'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const LEAK: PortalRequest = {
  id: id('e101'), number: '2026-00012', status: 'Waiting', title: 'Water on the floor', description: 'It drips from the pump.', categoryName: WATER.name,
  place: ['Main site', 'Laboratory'], asset: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false }, message: null,
  createdAt: '2026-12-24T09:00:00Z', decidedAt: null, files: [], form: null, canChange: true, version: 1,
};
export const REFUSED: PortalRequest = {
  ...LEAK, id: id('e102'), number: '2026-00007', status: 'Rejected', title: 'New chairs', asset: null, message: 'Please ask the purchasing team.',
  decidedAt: '2026-12-24T12:00:00Z', files: [{ id: id('e1f1'), name: 'chair.jpg', size: 120_000, scanState: 'Clean' }], canChange: false, version: 2,
};
export const requestItem = ({ id: own, number, status, title, place, createdAt }: PortalRequest): PortalRequestItem =>
  ({ id: own, number, status, title, place, createdAt });

export const SCANNED: RequestAsset = {
  id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, facilityId: SITE.id, locationId: BOOSTER.locationId, path: ['Main site', 'Laboratory'],
};

export const WAITING: ApprovalItem = {
  id: LEAK.id, number: LEAK.number, title: LEAK.title, description: LEAK.description, facilityId: SITE.id, place: LEAK.place, asset: LEAK.asset,
  categoryName: WATER.name, priority: 'VeryHigh', workTypeId: SERVICE_REQUEST.id, requesterName: 'Bora Kaya', createdAt: LEAK.createdAt, files: [], hasForm: false,
  similar: [{ id: id('e103'), number: '2026-00009', title: 'Pump is loud', status: 'InProgress' }],
  form: null, route: null, steps: [], isGuest: false, version: 1,
};

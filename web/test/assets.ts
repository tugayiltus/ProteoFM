import type { components } from '../src/api/schema';
import { DRIVE, POWER, PUMP } from './categories';
import { BUILDING, SITE } from './locations';
import { BORA } from './members';

export type AssetDetails = components['schemas']['AssetDetails'];
export type AssetItem = components['schemas']['AssetItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const BOOSTER: AssetDetails = {
  id: id('f1'), code: 'P-1', name: 'Booster pump', categoryId: PUMP.id, categoryName: PUMP.name, brand: 'Nordwell', model: 'NW 40', serialNumber: 'SN-778',
  facilityId: SITE.id, timeZone: 'Europe/Istanbul', locationId: BUILDING.id, path: [SITE.name, BUILDING.name], parent: null, criticality: 'High', operatingStatus: 'Running',
  operatingStatusSince: '2026-12-20T09:00:00Z', operatingStatusSource: null, operatingStatusReason: null,
  installedOn: '2026-01-01', warrantyStartsOn: '2026-01-01', warrantyEndsOn: '2027-12-31', departmentId: null, departmentName: null,
  responsible: { id: BORA.id, name: BORA.displayName, isActive: true }, maintainer: null, inspector: null,
  attributes: [
    { definitionId: POWER.id, group: 'Physical', label: 'Power', type: 'Number', unit: 'kW', value: '5.5' },
    { definitionId: DRIVE.id, group: 'Functional', label: 'Drive', type: 'Choice', unit: null, value: 'Belt' },
  ],
  otherAttributes: [], isActive: true, isSample: false, version: 3,
};
export const MOTOR: AssetDetails = {
  ...BOOSTER, id: id('f2'), code: 'P-1-M', name: 'Pump motor', parent: { id: BOOSTER.id, code: BOOSTER.code, name: BOOSTER.name, isSample: false },
  responsible: null, attributes: [], operatingStatus: 'NotTracked', criticality: 'Low',
};
export const SCRAPPED: AssetDetails = { ...BOOSTER, id: id('f3'), code: 'P-0', name: 'Old pump', operatingStatus: 'Down', isActive: false };
export const ASSETS = [BOOSTER, MOTOR, SCRAPPED];

export const itemOf = ({ id: assetId, code, name, categoryId, categoryName, serialNumber, criticality, operatingStatus, path, isActive, isSample }: AssetDetails): AssetItem =>
  ({ id: assetId, code, name, categoryId, categoryName, serialNumber, criticality, operatingStatus, path, isActive, isSample });

export const HISTORY: components['schemas']['AssetHistoryItem'][] = [
  { id: id('e9'), action: 'asset.updated', actorName: 'Ada Yılmaz', occurredAt: '2026-12-24T09:00:00Z' },
  { id: id('e8'), action: 'asset.created', actorName: null, occurredAt: '2026-12-20T09:00:00Z' },
];

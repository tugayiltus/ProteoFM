import type { components } from '../src/api/schema';

type RequestCategoryItem = components['schemas']['RequestCategoryItem'];
type ClosureCodeItem = components['schemas']['ClosureCodeItem'];
type WorkTypeItem = components['schemas']['WorkTypeItem'];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const WATER: RequestCategoryItem = { id: id('d1'), name: 'Water', priority: 'VeryHigh', requiresPhoto: true, requiresClosureCode: true, leastMinutes: 15, isActive: true, parentId: null, position: 0, description: null, icon: null, isSensitive: false, version: 1 };
export const HEATING: RequestCategoryItem = { id: id('d2'), name: 'Heating', priority: 'None', requiresPhoto: false, requiresClosureCode: false, leastMinutes: null, isActive: false, parentId: null, position: 0, description: null, icon: null, isSensitive: false, version: 2 };
export const REQUEST_CATEGORIES = [WATER, HEATING];

export const REPAIRED: ClosureCodeItem = { id: id('d6'), name: 'Repaired', isActive: true, version: 1 };
export const NO_FAULT: ClosureCodeItem = { id: id('d7'), name: 'No fault found', isActive: false, version: 2 };
export const CLOSURE_CODES = [REPAIRED, NO_FAULT];

export const INSPECTION: WorkTypeItem = { id: id('d3'), key: 'inspection', name: null, isActive: true, version: 1 };
export const SERVICE_REQUEST: WorkTypeItem = { id: id('d4'), key: 'service_request', name: null, isActive: true, version: 1 };
export const CLEANING: WorkTypeItem = { id: id('d5'), key: null, name: 'Cleaning', isActive: true, version: 3 };
export const WORK_TYPES = [INSPECTION, SERVICE_REQUEST, CLEANING];
/** Out of use, but still named where somebody was limited to it. */
export const NO_LONGER_USED: WorkTypeItem = { id: id('d8'), key: null, name: 'Old kind', isActive: false, version: 4 };

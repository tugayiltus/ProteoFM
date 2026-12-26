import type { components } from '../src/api/schema';

export type CategoryItem = components['schemas']['CategoryItem'];
type AttributeItem = CategoryItem['attributes'][number];

const id = (last: string) => `0199b3a0-0000-7000-8000-0000000000${last}`;

export const POWER: AttributeItem = {
  id: id('c1'), key: 'power', group: 'Physical', label: 'Power', type: 'Number', unit: 'kW', options: [], isRequired: true, isActive: true,
};
export const DRIVE: AttributeItem = {
  id: id('c2'), key: 'drive', group: 'Functional', label: 'Drive', type: 'Choice', unit: null, options: ['Belt', 'Direct'], isRequired: false, isActive: true,
};
export const COLOR: AttributeItem = {
  id: id('c3'), key: 'color', group: 'Physical', label: 'Color', type: 'Text', unit: null, options: [], isRequired: false, isActive: false,
};

export const PUMP: CategoryItem = { id: id('b1'), code: 'PUMP', name: 'Pumps', attributes: [POWER, DRIVE, COLOR], isActive: true, isSample: false, version: 4 };
export const FAN: CategoryItem = { id: id('b2'), code: 'FAN', name: 'Fans', attributes: [], isActive: true, isSample: false, version: 1 };
export const OLD: CategoryItem = { id: id('b3'), code: 'OLD', name: 'Old machines', attributes: [], isActive: false, isSample: false, version: 2 };
export const CATEGORIES = [PUMP, FAN, OLD];

import type { components } from '../src/api/schema';
import { CLEANING, INSPECTION } from './workCatalog';

type WorkOrderTemplateItem = components['schemas']['WorkOrderTemplateItem'];

/** A template that says nothing about materials, or whose materials are hidden from the person. */
export const NO_MATERIALS: WorkOrderTemplateItem['materials'] = {
  parts: [], expectedCost: null, currency: null, document: null, vendor: null, requiresParts: false,
};

export const FILTER_CHANGE: WorkOrderTemplateItem = {
  id: '0199b3a0-0000-7000-8000-0000000000e1', name: 'Filter change', title: 'Change the filter', description: 'Use the filter from the store.',
  workType: INSPECTION, priority: 'High', estimateMinutes: 45, department: null, procedure: null, followUps: [], materials: NO_MATERIALS,
  isActive: true, version: 1,
};
export const WINDOWS: WorkOrderTemplateItem = {
  id: '0199b3a0-0000-7000-8000-0000000000e2', name: 'Windows', title: 'Clean the windows', description: 'Outside and inside.',
  workType: { ...CLEANING, isActive: false }, priority: 'None', estimateMinutes: null, department: null, procedure: null, followUps: [], materials: NO_MATERIALS,
  isActive: false, version: 2,
};
export const TEMPLATES = [FILTER_CHANGE, WINDOWS];

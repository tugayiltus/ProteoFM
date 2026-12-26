import type { components } from '../src/api/schema';
import { CLEANING, INSPECTION } from './workCatalog';

type WorkOrderTemplateItem = components['schemas']['WorkOrderTemplateItem'];

export const FILTER_CHANGE: WorkOrderTemplateItem = {
  id: '0199b3a0-0000-7000-8000-0000000000e1', name: 'Filter change', title: 'Change the filter', description: 'Use the filter from the store.',
  workType: INSPECTION, priority: 'High', estimateMinutes: 45, department: null, procedure: null, followUps: [], isActive: true, version: 1,
};
export const WINDOWS: WorkOrderTemplateItem = {
  id: '0199b3a0-0000-7000-8000-0000000000e2', name: 'Windows', title: 'Clean the windows', description: 'Outside and inside.',
  workType: { ...CLEANING, isActive: false }, priority: 'None', estimateMinutes: null, department: null, procedure: null, followUps: [], isActive: false,
  version: 2,
};
export const TEMPLATES = [FILTER_CHANGE, WINDOWS];

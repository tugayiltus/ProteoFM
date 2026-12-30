import type { components } from '../src/api/schema';
import { MANUAL } from './files';
import { SMALL_SEAL } from './parts';
import { FILTER_CHANGE } from './templates';
import { PUMP_CARE } from './vendors';
import { PUMP_TEMPLATE } from './workProcedure';

type Schemas = components['schemas'];

/** A template that brings two seals and a spare one, a document, a vendor and what the work usually costs. */
export const SEAL_CHANGE: Schemas['WorkOrderTemplateItem'] = {
  ...FILTER_CHANGE, id: '0199b3a0-0000-7000-8000-0000000000e7', name: 'Seal change', procedure: PUMP_TEMPLATE.procedure,
  materials: {
    parts: [{
      partId: SMALL_SEAL.id, sku: SMALL_SEAL.sku, name: SMALL_SEAL.name, unit: SMALL_SEAL.unit, quantity: 2, spareQuantity: 1, needsSerial: true,
      isActive: true,
    }],
    expectedCost: 450, currency: 'TRY', document: { id: MANUAL.id, name: MANUAL.name }, vendor: { id: PUMP_CARE.id, name: PUMP_CARE.name },
    requiresParts: true,
  },
};

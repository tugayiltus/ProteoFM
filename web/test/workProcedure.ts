import type { components } from '../src/api/schema';
import { FORM, LEAKS, PUMP_ROUND } from './procedures';
import { ELECTRIC } from './teams';
import { FILTER_CHANGE } from './templates';
import { PUMP_CHECK } from './workOrders';

type Schemas = components['schemas'];

/** Work that has not begun yet, with the first version of a procedure that has a second one. */
export const BOUND: Schemas['WorkOrderDetails'] = {
  ...PUMP_CHECK, procedure: { procedureId: PUMP_ROUND.id, number: 1, title: 'First pump round' }, canBindProcedure: true,
};
export const READING: Schemas['PublishedProcedureDetail'] = {
  versionId: '0199b3a0-0000-7000-8000-0000000010e1', number: 1, title: 'First pump round', description: 'Walk around the pump.', publishedAt: '2026-11-01T08:00:00Z', definition: FORM, files: [],
};

/** A template with a department, a procedure and the work that can follow from a leak. */
export const PUMP_TEMPLATE: Schemas['WorkOrderTemplateItem'] = {
  ...FILTER_CHANGE, id: '0199b3a0-0000-7000-8000-0000000000e5', name: 'Pump template', department: { id: ELECTRIC.id, name: ELECTRIC.name },
  procedure: { id: PUMP_ROUND.id, code: PUMP_ROUND.code, title: PUMP_ROUND.title, publishedNumber: 2, isActive: true },
  followUps: [{ fieldId: LEAKS, templateId: FILTER_CHANGE.id, templateName: FILTER_CHANGE.name, isActive: true }],
};

/** The template beside the work: it replaces the description and fills in the procedure. */
export const DIFFERENCE: Schemas['TemplateDifference'] = {
  templateId: PUMP_TEMPLATE.id, templateVersion: 1, version: PUMP_CHECK.version, overwrites: ['description'],
  current: { description: PUMP_CHECK.description, estimateMinutes: 45, team: null, department: null, procedure: null },
  proposed: {
    description: PUMP_TEMPLATE.description, estimateMinutes: 45, team: null, department: null,
    procedure: { procedureId: PUMP_ROUND.id, number: 2, title: PUMP_ROUND.title },
  },
};

import type { components } from '../../api/schema';
import { isAllowedSomewhere, type Account } from '../../api/session';
import { partEntry, type PartEntry } from '../parts/parts';
import { refused } from '../parts/useNumbers';
import type { WorkOrderTemplateItem } from './templates';

type TemplatePartChoice = components['schemas']['TemplatePartChoice'];

/** What the server tells this person about the materials of a template. The rest is hidden, and must not be sent back as empty. */
export const seenMaterials = (account: Account) => ({
  parts: isAllowedSomewhere(account, 'ViewStock'),
  cost: isAllowedSomewhere(account, 'ViewStockCosts'),
  vendor: isAllowedSomewhere(account, 'ViewVendors'),
});

/** What the server can refuse in a line. It names the field, but not the line. */
export const PART_NUMBERS = ['quantity', 'spareQuantity'] as const;
export type PartNumber = typeof PART_NUMBERS[number];

/** The name of one number, so that a text that is none can stop the form. */
export const numberName = (key: string, name: PartNumber) => `${name}.${key}`;

/** One line of the parts of a template. The quantities stay texts, so an empty field is no zero. */
export interface TemplatePart {
  key: string; part: PartEntry | null; quantity: string; spareQuantity: string; needsSerial: boolean; isArchived: boolean;
}

export const NO_PART: Omit<TemplatePart, 'key'> = { part: null, quantity: '', spareQuantity: '', needsSerial: false, isArchived: false };

export const templatePartsOf = (template: WorkOrderTemplateItem | null): TemplatePart[] => (template?.materials.parts ?? []).map((one) => ({
  key: one.partId,
  part: partEntry({ id: one.partId, sku: one.sku, name: one.name, unit: one.unit }),
  quantity: one.quantity.toString(),
  spareQuantity: one.spareQuantity === 0 ? '' : one.spareQuantity.toString(),
  needsSerial: one.needsSerial,
  isArchived: !one.isActive,
}));

export const choicesOf = (parts: readonly TemplatePart[]): TemplatePartChoice[] => parts.map(({ part, quantity, spareQuantity, needsSerial }) => ({
  partId: part?.id ?? '', quantity: Number(quantity), spareQuantity: Number(spareQuantity), needsSerial,
}));

export const isTwice = (parts: readonly TemplatePart[], one: TemplatePart) => (
  one.part !== null && parts.some(({ key, part }) => key !== one.key && part?.id === one.part?.id)
);

/** Stops the form while a line is not complete or names a part again. */
export function checkTemplateParts(parts: readonly TemplatePart[]) {
  if (parts.some(({ part, quantity }) => part === null || quantity === '')) {
    throw refused({ parts: ['required'] });
  }

  if (parts.some((one) => isTwice(parts, one))) {
    throw refused({ parts: ['part_twice'] });
  }
}

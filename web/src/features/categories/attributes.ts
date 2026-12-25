import type { components } from '../../api/schema';
import type { AttributeItem } from './categories';

type AttributeInput = components['schemas']['AttributeInput'];

const LONGEST_KEY = 50;
/** Letters that Unicode does not take apart into a plain letter and a mark. */
const PLAIN_LETTERS: Readonly<Record<string, string>> = { ı: 'i', ß: 'ss', ø: 'o', æ: 'ae', œ: 'oe', ł: 'l' };

/** One field while it is being edited. Fields that are not saved yet have no key. */
export interface FieldRow {
  id: string;
  key: string | null;
  group: AttributeInput['group'];
  label: string;
  type: AttributeInput['type'];
  unit: string;
  /** One option in each line. */
  options: string;
  isRequired: boolean;
}

/** Makes the lasting key of a new field from its first label. */
export function keyFor(label: string, taken: ReadonlySet<string>): string {
  const plain = label.toLowerCase().normalize('NFKD').replace(/\p{M}/gu, '')
    .replace(/[ıßøæœł]/g, (letter) => PLAIN_LETTERS[letter] ?? '')
    .replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '');
  const base = (/^[a-z]/.test(plain) ? plain : `field_${plain}`).slice(0, LONGEST_KEY).replace(/_+$/, '');
  let key = base;
  for (let number = 2; taken.has(key); number += 1) {
    const ending = `_${number}`;
    key = base.slice(0, LONGEST_KEY - ending.length) + ending;
  }

  return key;
}

export const optionsOf = (row: FieldRow) => row.options.split('\n').map((line) => line.trim()).filter(Boolean);

export const rowOf = ({ id, key, group, label, type, unit, options, isRequired }: AttributeItem): FieldRow =>
  ({ id, key, group, label, type, unit: unit ?? '', options: options.join('\n'), isRequired });

export const newRow = (): FieldRow =>
  ({ id: crypto.randomUUID(), key: null, group: 'Physical', label: '', type: 'Text', unit: '', options: '', isRequired: false });

/** What the server gets. A unit or options that no longer fit the kind of value are left out. */
export function inputsOf(rows: readonly FieldRow[], saved: readonly AttributeItem[]): AttributeInput[] {
  // Removed and inactive fields keep their keys, so a new field never takes over their values.
  const taken = new Set(saved.map(({ key }) => key));
  return rows.map((row) => {
    const key = row.key ?? keyFor(row.label, taken);
    taken.add(key);
    return {
      key,
      group: row.group,
      label: row.label.trim(),
      type: row.type,
      unit: row.type === 'Number' ? row.unit.trim() || null : null,
      options: row.type === 'Choice' ? optionsOf(row) : [],
      isRequired: row.isRequired,
    };
  });
}

import type { Definition, Field, Section } from './definition';

/** The parts of a section or a field that the comparison names. Everything else counts as "more". */
export const PARTS = [
  'title', 'code', 'number', 'label', 'section', 'order', 'phase', 'itemCode', 'instructions', 'isRequired', 'visibleWhen', 'requiredWhen', 'limits',
  'expected', 'options', 'files', 'picture', 'note', 'webAddress', 'document', 'video', 'responsible', 'asset', 'marks', 'more',
] as const;
export type Part = (typeof PARTS)[number];

export interface Difference {
  id: string;
  /** The last control belongs to the whole form, so it has no name and no parts. */
  what: 'section' | 'field' | 'lastControl';
  /** Where it is found: only in the own draft, only in the saved one, or in both with other content. */
  kind: 'onlyMine' | 'onlyTheirs' | 'changed';
  name: string;
  parts: Part[];
}

const PART_OF: Record<string, Part> = {
  title: 'title', code: 'code', number: 'number', label: 'label', phase: 'phase', itemCode: 'itemCode', instructions: 'instructions', isRequired: 'isRequired',
  visibleWhen: 'visibleWhen', requiredWhen: 'requiredWhen', unit: 'limits', precision: 'limits', minimum: 'limits', maximum: 'limits',
  expected: 'expected', options: 'options', contentTypes: 'files', largestBytes: 'files', fileId: 'picture', note: 'note', webAddress: 'webAddress',
  documentId: 'document', videoId: 'video', responsibleId: 'responsible', responsibleRole: 'responsible', assetId: 'asset',
  mayBeNotApplicable: 'marks', weight: 'marks', isCritical: 'marks', needsPhotoOnFailure: 'marks', mustReview: 'marks',
};

/** The same text for the same content. A property that is empty is the same as one that is missing. */
export const textOf = (value: unknown): string => JSON.stringify(value, (_key, one: unknown) => {
  if (one === null || one === false || typeof one !== 'object' || Array.isArray(one)) {
    return one;
  }

  return Object.fromEntries(Object.entries(one).filter(([, part]) => part !== null && part !== undefined && part !== false).sort(([a], [b]) => (a < b ? -1 : 1)));
});

const partsOf = (mine: object, theirs: object, ignored: string): Part[] => {
  const one = new Map(Object.entries(mine));
  const other = new Map(Object.entries(theirs));
  const names = [...new Set([...one.keys(), ...other.keys()])].filter((name) => name !== ignored);
  const isEmpty = (value: unknown) => value === undefined || value === null || value === false;
  const changed = names.filter((name) => {
    const a: unknown = one.get(name);
    const b: unknown = other.get(name);
    return !(isEmpty(a) && isEmpty(b)) && textOf({ a }) !== textOf({ a: b });
  });
  return [...new Set(changed.map((name) => PART_OF[name] ?? 'more'))];
};

/** The ids in the order of a draft, without those that the other draft does not have. */
const orderOf = (items: readonly { id: string }[], others: readonly { id: string }[]) => {
  const known = new Set(others.map(({ id }) => id));
  return items.map(({ id }) => id).filter((id) => known.has(id));
};

/** The entries whose neighbour before them is another one. */
const moved = (mine: readonly { id: string }[], theirs: readonly { id: string }[]) => {
  const one = orderOf(mine, theirs);
  const other = orderOf(theirs, mine);
  const before = new Map(other.map((id, index) => [id, other[index - 1]]));
  return new Set(one.filter((id, index) => before.get(id) !== one[index - 1]));
};

interface Placed { field: Field; section: Section }

const placed = ({ sections }: Definition) => new Map<string, Placed>(
  sections.flatMap((section) => section.fields.map((field): [string, Placed] => [field.id, { field, section }])),
);

const kindOf = (mine: string | null | undefined, theirs: string | null | undefined): Difference['kind'] => {
  if (mine && theirs) {
    return 'changed';
  }

  return mine ? 'onlyMine' : 'onlyTheirs';
};

/** What is different between the own draft and the saved one, in the order of the own draft. */
export function differencesOf(mine: Definition, theirs: Definition): Difference[] {
  const theirSections = new Map(theirs.sections.map((section) => [section.id, section]));
  const mySections = new Set(mine.sections.map(({ id }) => id));
  const movedSections = moved(mine.sections, theirs.sections);
  const myFields = placed(mine);
  const theirFields = placed(theirs);
  const found: Difference[] = [];
  const add = (what: Difference['what'], kind: Difference['kind'], id: string, name: string, parts: Part[] = []) => {
    found.push({ id, what, kind, name, parts });
  };

  if ((mine.lastControlProcedureId ?? null) !== (theirs.lastControlProcedureId ?? null)) {
    add('lastControl', kindOf(mine.lastControlProcedureId, theirs.lastControlProcedureId), '', '');
  }

  for (const section of mine.sections) {
    const other = theirSections.get(section.id);
    const parts = other ? partsOf(section, other, 'fields') : [];
    if (!other) {
      add('section', 'onlyMine', section.id, section.title);
    } else if (parts.length > 0 || movedSections.has(section.id)) {
      add('section', 'changed', section.id, section.title, movedSections.has(section.id) ? [...parts, 'order'] : parts);
    }

    const movedFields = moved(section.fields, other?.fields ?? []);
    for (const field of section.fields) {
      const twin = theirFields.get(field.id);
      if (!twin) {
        add('field', 'onlyMine', field.id, field.label);
        continue;
      }

      const changes: Part[] = [
        ...partsOf(field, twin.field, ''),
        ...(twin.section.id === section.id ? [] : ['section' as const]),
        ...(movedFields.has(field.id) ? ['order' as const] : []),
      ];
      if (changes.length > 0) {
        add('field', 'changed', field.id, field.label, changes);
      }
    }
  }

  for (const section of theirs.sections) {
    if (!mySections.has(section.id)) {
      add('section', 'onlyTheirs', section.id, section.title);
    }

    for (const field of section.fields) {
      if (!myFields.has(field.id)) {
        add('field', 'onlyTheirs', field.id, field.label);
      }
    }
  }

  return found;
}

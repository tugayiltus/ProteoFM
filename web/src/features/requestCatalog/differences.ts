import type { FormDefinition } from './form';

interface Part { what: 'field' | 'section'; name: string; text: string }
interface Difference { id: string; what: 'field' | 'section'; kind: 'changed' | 'onlyMine' | 'onlyTheirs'; name: string }

/** The sections and the fields that are not the same in both drafts. The names are those of the own draft where it has one. */
export function differencesOf(mine: FormDefinition, theirs: FormDefinition): Difference[] {
  // The place of a part belongs to it, so a moved field counts as changed.
  const partsOf = ({ sections }: FormDefinition) => new Map<string, Part>(sections.flatMap(({ fields, ...section }, place) => [
    [section.id, { what: 'section', name: section.title, text: JSON.stringify([place, section.title]) }] satisfies [string, Part],
    ...fields.map((field, at) => [field.id, { what: 'field', name: field.label, text: JSON.stringify([section.id, at, field]) }] satisfies [string, Part]),
  ]));
  const [own, other] = [partsOf(mine), partsOf(theirs)];
  return [...new Set([...own.keys(), ...other.keys()])].flatMap((id): Difference[] => {
    const [left, right] = [own.get(id), other.get(id)];
    if (left && right) {
      return left.text === right.text ? [] : [{ id, what: left.what, name: left.name, kind: 'changed' }];
    }

    return [left, right].flatMap((part) => (part ? [{ id, what: part.what, name: part.name, kind: left ? 'onlyMine' as const : 'onlyTheirs' as const }] : []));
  });
}

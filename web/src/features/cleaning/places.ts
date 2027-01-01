import { placeName, type Entry } from '../assets/assets';
import { wayTo, type LocationItem } from '../locations/locations';
import type { ProgramDetails, ProgramTerms } from './programs';

/** The words that differ between the round of a cleaner and the route of a guard. */
export interface PlaceTexts {
  help: 'cleaningPrograms.placesHelp' | 'patrolRoutes.pointsHelp';
  /** Why no place can be added yet. */
  first: 'cleaningPrograms.zoneFirst' | 'inspectionPrograms.siteFirst';
  person: 'cleaningPrograms.person' | 'patrolRoutes.person';
}

/** The most places of a round. The server refuses more. */
export const MAX_PLACES = 100;

/** A place as the form keeps it: with the names that the person has seen, and an id for its position in the list. */
export interface PlaceDraft {
  id: string;
  place: Entry;
  procedure: Entry;
  person: Entry;
  hint: string;
}

export function draftsOf({ terms, labels }: ProgramDetails['program']): PlaceDraft[] {
  return terms.checkpoints.map(({ locationId, procedureId, assigneeId, hint }, index) => {
    const label = labels[index];
    return {
      id: `${index}`,
      place: { id: locationId ?? '', label: placeName(label?.path ?? []) },
      procedure: { id: procedureId, label: label?.procedureTitle ?? '–' },
      person: { id: assigneeId, label: label?.assigneeName ?? '–' },
      hint: hint ?? '',
    };
  });
}

export const checkpointsOf = (drafts: readonly PlaceDraft[]): ProgramTerms['checkpoints'] => drafts.map(({ place, procedure, person, hint }) => ({
  locationId: place.id, assetId: null, procedureId: procedure.id, assigneeId: person.id, hint: hint.trim() || null,
}));

/** The active places from this one down, with their way from the site. The present one stays, also when it is inactive. */
export function placesBelow(tree: LocationItem[], top: string, present: string | null) {
  const byId = new Map(tree.map((item) => [item.id, item]));
  return tree.flatMap((item) => {
    const way = wayTo(byId, item);
    if (!way.some(({ id }) => id === top) || !(item.isActive || item.id === present)) {
      return [];
    }

    return [{ value: item.id, label: (way.length > 1 ? way.slice(1) : way).map(({ name }) => name).join(' › ') }];
  });
}

/** The entries of a list that a person writes one below the other. */
export const linesOf = (text: string) => text.split('\n').map((line) => line.trim()).filter(Boolean);

const FAULT = /^checkpoints\[(\d+)\]\.(\w+)$/;
const FAULT_FIELDS = ['locationId', 'procedureId', 'assigneeId', 'hint'] as const;
export type PlaceField = (typeof FAULT_FIELDS)[number];
export interface PlaceFault { index: number; field: PlaceField; code: string }

/** What the server refused at single places. It names them by their position. */
export function faultsOf(fields: Readonly<Record<string, readonly string[]>>): PlaceFault[] {
  return Object.entries(fields).flatMap(([name, [code = 'invalid']]) => {
    const [, position, field] = FAULT.exec(name) ?? [];
    const known = FAULT_FIELDS.find((one) => one === field);
    return known ? [{ index: Number(position), field: known, code: code.replaceAll('.', '_') }] : [];
  });
}

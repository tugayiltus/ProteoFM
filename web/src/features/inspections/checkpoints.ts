import type { TFunction } from 'i18next';
import { assetEntry, placeName, type Entry } from '../assets/assets';
import type { ProgramDetails, ProgramTerms } from './programs';

/** The most checkpoints of a round. The server refuses more. */
export const MAX_CHECKPOINTS = 100;

/** A checkpoint as the form keeps it: with the names that the person has seen, and an id for its place in the list. */
export interface CheckpointDraft {
  id: string;
  place: Entry | null;
  asset: Entry | null;
  procedure: Entry;
  person: Entry;
  hint: string;
}

export function draftsOf(t: TFunction, { terms, labels }: Pick<ProgramDetails, 'terms' | 'labels'>): CheckpointDraft[] {
  return terms.checkpoints.map(({ locationId, assetId, procedureId, assigneeId, hint }, index) => {
    const label = labels[index];
    return {
      id: `${index}`,
      place: locationId ? { id: locationId, label: placeName(label?.path ?? []) } : null,
      asset: assetId ? (label?.asset ? assetEntry(t, label.asset) : { id: assetId, label: '–' }) : null,
      procedure: { id: procedureId, label: label?.procedureTitle ?? '–' },
      person: { id: assigneeId, label: label?.assigneeName ?? '–' },
      hint: hint ?? '',
    };
  });
}

export const checkpointsOf = (drafts: readonly CheckpointDraft[]): ProgramTerms['checkpoints'] => drafts.map(({ place, asset, procedure, person, hint }) => ({
  locationId: place?.id ?? null, assetId: asset?.id ?? null, procedureId: procedure.id, assigneeId: person.id, hint: hint.trim() || null,
}));

const FAULT = /^checkpoints\[(\d+)\]\.(\w+)$/;
const FAULT_FIELDS = ['locationId', 'assetId', 'procedureId', 'assigneeId', 'hint'] as const;
export type CheckpointField = (typeof FAULT_FIELDS)[number];
export interface CheckpointFault { index: number; field: CheckpointField; code: string }

/** What the server refused at single checkpoints. It names them by their position. */
export function faultsOf(fields: Readonly<Record<string, readonly string[]>>): CheckpointFault[] {
  return Object.entries(fields).flatMap(([name, [code = 'invalid']]) => {
    const [, position, field] = FAULT.exec(name) ?? [];
    const known = FAULT_FIELDS.find((one) => one === field);
    return known ? [{ index: Number(position), field: known, code: code.replaceAll('.', '_') }] : [];
  });
}

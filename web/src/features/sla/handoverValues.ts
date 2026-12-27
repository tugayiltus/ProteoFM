import type { components } from '../../api/schema';

export type EscalationTarget = components['schemas']['EscalationTarget'];

export const TEAM = 'team';
export const PERSON = 'person';

/** The names of the three values of a form that say who gets work. */
export interface TargetFields { kind: string; team: string; person: string }

export const targetValues = ({ kind, team, person }: TargetFields, target: EscalationTarget | null | undefined): Record<string, string> => ({
  [kind]: (target?.teamId && TEAM) || (target?.assigneeId && PERSON) || '',
  [team]: target?.teamId ?? '',
  [person]: target?.assigneeId ?? '',
});

/** What the form says: no target, a target, or the field that still needs one. */
export function readTarget({ kind, team, person }: TargetFields, values: Record<string, string>): { target: EscalationTarget | null; missing: string | null } {
  const chosen = values[kind];
  if (!chosen) {
    return { target: null, missing: null };
  }

  const field = chosen === TEAM ? team : person;
  const id = values[field];
  return id
    ? { target: chosen === TEAM ? { teamId: id, assigneeId: null } : { teamId: null, assigneeId: id }, missing: null }
    : { target: null, missing: field };
}

/** The values of a form that say to whom one level hands the work over. */
export const handoverFields = (number: number) => (
  { kind: `handover${number}`, team: `team${number}`, person: `person${number}` } as const
);

export const handoverValues = (number: number, target: EscalationTarget | null | undefined) => targetValues(handoverFields(number), target);

export const readHandover = (values: Record<string, string>, number: number) => readTarget(handoverFields(number), values);

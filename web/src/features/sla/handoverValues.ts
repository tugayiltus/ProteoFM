import type { components } from '../../api/schema';

export type EscalationTarget = components['schemas']['EscalationTarget'];

export const TEAM = 'team';
export const PERSON = 'person';

/** The values of a form that say to whom one level hands the work over. */
export const handoverFields = (number: number) => (
  { kind: `handover${number}`, team: `team${number}`, person: `person${number}` } as const
);

export function handoverValues(number: number, target: EscalationTarget | null | undefined): Record<string, string> {
  const { kind, team, person } = handoverFields(number);
  return {
    [kind]: (target?.teamId && TEAM) || (target?.assigneeId && PERSON) || '',
    [team]: target?.teamId ?? '',
    [person]: target?.assigneeId ?? '',
  };
}

/** What the form says about one level: no target, a target, or the field that still needs one. */
export function readHandover(values: Record<string, string>, number: number): { target: EscalationTarget | null; missing: string | null } {
  const { kind, team, person } = handoverFields(number);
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

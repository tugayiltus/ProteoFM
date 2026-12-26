import type { components } from '../../api/schema';
import type { Field, Phase, Section } from './definition';
import { PHASES } from './definition';

type Schemas = components['schemas'];

export type Answer = Schemas['ProcedureAnswer'];
export type AnswerOf<T extends NonNullable<Answer['type']>> = Extract<Answer, { type?: T }>;
export type FieldState = Schemas['FieldState'];
/** The answers that were given so far, by the id of their field. */
export type Answers = Readonly<Record<string, Answer>>;

export const isAnswer = <T extends NonNullable<Answer['type']>>(answer: Answer | undefined, type: T): answer is AnswerOf<T> => answer?.type === type;

/** Gives, changes or takes back one answer. */
export function withAnswer(answers: Answers, fieldId: string, answer: Answer | null): Answers {
  const others = Object.fromEntries(Object.entries(answers).filter(([id]) => id !== fieldId));
  return answer ? { ...others, [fieldId]: answer } : others;
}

export interface Step { phase: Phase; sections: { section: Section; fields: Field[] }[] }

/** The form as it is filled in: first by stage of the work, then by section. With states, only what the server calls visible is in it. */
export function stepsOf(sections: readonly Section[], states?: ReadonlyMap<string, FieldState>): Step[] {
  const isShown = ({ id }: Field) => !states || states.get(id)?.isVisible === true;
  return PHASES
    .map((phase) => ({
      phase,
      sections: sections
        .map((section) => ({ section, fields: section.fields.filter((field) => field.phase === phase && isShown(field)) }))
        .filter(({ fields }) => fields.length > 0),
    }))
    .filter((step) => step.sections.length > 0);
}

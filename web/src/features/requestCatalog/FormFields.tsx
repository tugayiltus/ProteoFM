import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { AnswerInput } from './AnswerInput';
import { withAnswer, type Answers, type FieldState } from './answers';
import type { FormDefinition } from './form';

interface Props {
  definition: FormDefinition;
  states: readonly FieldState[];
  answers: Answers;
  isChecked: boolean;
  /** What the server has found, by the id of the field. */
  refusals?: Readonly<Record<string, string>>;
  onChange: (answers: Answers, fieldId: string) => void;
  /** Watches a field for a text that it cannot read. */
  watch?: (fieldId: string) => (error: object | null) => void;
}

/** The visible fields of a form under the titles of their sections. A section without a visible field is not shown. */
export function FormFields({ definition, states, answers, isChecked, refusals = {}, onChange, watch }: Props) {
  const visible = new Map(states.filter(({ isVisible }) => isVisible).map((state) => [state.fieldId, state]));
  return definition.sections.filter(({ fields }) => fields.some(({ id }) => visible.has(id))).map((section) => (
    <VStack key={section.id} gap={4} role="group" aria-label={section.title}>
      <Heading level={4} accessibilityLevel={3}>{section.title}</Heading>
      {section.fields.map((field) => {
        const state = visible.get(field.id);
        return state && (
          <AnswerInput
            key={field.id}
            field={field}
            state={state}
            answer={answers[field.id]}
            isChecked={isChecked}
            refusal={refusals[field.id]}
            onAnswer={(answer) => onChange(withAnswer(answers, field.id, answer), field.id)}
            onEntryErrorChange={watch?.(field.id)}
          />
        );
      })}
    </VStack>
  ));
}

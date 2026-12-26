import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { isOfType, type FormField } from '../requestCatalog/form';
import type { RuleAnswer } from './routing';

const [YES, NO] = ['yes', 'no'];

interface Props {
  fields: readonly FormField[];
  answers: readonly RuleAnswer[];
  /** What stands in a field without a choice. */
  placeholder: string;
  /** So many questions can have an answer. */
  most?: number;
  onChange: (answers: RuleAnswer[]) => void;
}

/** One answer for each question of a form that has fixed answers. */
export function AnswerChoices({ fields, answers, placeholder, most = Infinity, onChange }: Props) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      {fields.map((field) => {
        const answer = answers.find(({ fieldId }) => fieldId === field.id);
        const isChoice = isOfType(field, 'singleChoice', 'multipleChoice');
        const options = isChoice
          ? field.options.map(({ id, label }) => ({ value: id, label }))
          : [{ value: YES, label: t('common.yes') }, { value: NO, label: t('common.no') }];
        const value = answer?.optionId ?? (typeof answer?.yes === 'boolean' ? (answer.yes ? YES : NO) : null);
        return (
          <Selector
            key={field.id}
            label={field.label}
            placeholder={placeholder}
            value={value}
            options={options}
            isDisabled={!answer && answers.length >= most}
            onChange={(next) => {
              const others = answers.filter(({ fieldId }) => fieldId !== field.id);
              onChange(next === null ? others : [
                ...others, { fieldId: field.id, optionId: isChoice ? next : null, yes: isChoice ? null : next === YES },
              ]);
            }}
            hasClear
          />
        );
      })}
    </VStack>
  );
}

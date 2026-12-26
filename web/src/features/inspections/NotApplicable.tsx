import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { Answer } from '../procedures/answers';
import { limited, LONGEST } from '../procedures/textLimits';

interface Props {
  fieldId: string;
  label: string;
  isChosen: boolean;
  reason: string;
  onChoose: (isChosen: boolean) => void;
  onAnswer: (answer: Answer | null) => void;
}

/** Says that a question does not apply here. That counts only with a reason. */
export function NotApplicable({ fieldId, label, isChosen, reason, onChoose, onAnswer }: Props) {
  const { t } = useTranslation();
  return (
    <VStack gap={2}>
      <CheckboxInput label={t('inspections.notApplicable', { label })} value={isChosen} onChange={onChoose} />
      {isChosen && (
        <TextInput
          label={t('approvals.reason')}
          description={t('inspections.notApplicableHelp')}
          isRequired
          {...limited({
            value: reason,
            onChange: (next) => onAnswer(next.trim() ? { type: 'notApplicable', fieldId, reason: next } : null),
          }, LONGEST.note)}
        />
      )}
    </VStack>
  );
}

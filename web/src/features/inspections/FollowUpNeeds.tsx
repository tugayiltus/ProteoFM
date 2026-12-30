import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import type { Field } from '../procedures/definition';
import { readLabel, type ReadPart } from '../procedures/readPart';
import { NO_NEED, type Needs } from './followUps';

interface Props {
  /** The questions with an answer outside the expected range. */
  fields: Field[];
  needs: Needs;
  onChange: (needs: Needs) => void;
  read: ReadPart;
}

/** What the work that follows has to know: which piece it is about, and whether another company is needed. Both can stay empty. */
export function FollowUpNeeds({ fields, needs, onChange, read }: Props) {
  const { t } = useTranslation();
  return fields.map((field) => {
    const { text, lang } = readLabel(field, read);
    const need = needs[field.id] ?? NO_NEED;
    const change = (part: Partial<typeof need>) => onChange({ ...needs, [field.id]: { ...need, ...part } });
    return (
      <VStack key={field.id} gap={2} role="group" aria-label={t('inspections.followUp.of', { label: text })}>
        <Text type="label"><span lang={lang}>{text}</span></Text>
        <Text color="secondary">{t('inspections.followUp.outside')}</Text>
        <TextInput
          label={t('inspections.followUp.serial')}
          description={t('inspections.followUp.serialHelp')}
          value={need.serial}
          onChange={(serial) => change({ serial })}
        />
        <CheckboxInput
          label={t('inspections.followUp.service')}
          description={t('inspections.followUp.serviceHelp')}
          value={need.needsService}
          onChange={(needsService) => change({ needsService })}
        />
      </VStack>
    );
  });
}

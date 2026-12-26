import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDebounced } from '../../shell/useDebounced';
import { AnswerField, type Entry } from './AnswerField';
import { StepContents } from './StepContents';
import { stepsOf, withAnswer, type Answers } from './answers';
import { hasContents, type Definition } from './definition';
import type { FileItem } from './procedureFiles';
import { useEvaluation, type Tried } from './procedures';

/** The width of a common phone, in pixels. */
const PHONE_WIDTH = 390;

interface Props {
  tried: Tried;
  title: string;
  definition: Definition;
  files: FileItem[];
  /** The language of the texts of the form when it is not the one of the interface. */
  language?: string;
  onRestart: () => void;
}

/** The form in one narrow column, as somebody fills it in on site. The server evaluates every answer, and nothing is stored. */
export function PhoneForm({ tried, title, definition, files, language, onRestart }: Props) {
  const { t } = useTranslation();
  const [answers, setAnswers] = useState<Answers>({});
  const [entries, setEntries] = useState<Readonly<Record<string, Entry>>>({});
  const [isChecked, setIsChecked] = useState(false);
  const { data, error, isPlaceholderData } = useEvaluation(tried, Object.values(useDebounced(answers)));
  const states = new Map(data?.fields.map((state) => [state.fieldId, state]));
  const open = data?.fields.filter(({ isVisible, fault }) => isVisible && fault).length ?? 0;
  return (
    <Card maxWidth={PHONE_WIDTH} width="100%">
      <VStack gap={5}>
        <Heading level={3} accessibilityLevel={2}><span lang={language}>{title}</span></Heading>
        <ProblemBanner error={error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {stepsOf(definition.sections, states).map(({ phase, sections }) => (
          <VStack key={phase} gap={4} role="group" aria-label={t(`procedures.phase.${phase}`)}>
            <Heading level={4} accessibilityLevel={3}>{t(`procedures.phase.${phase}`)}</Heading>
            {sections.map(({ section, fields }) => (
              <VStack key={section.id} gap={4}>
                <Text type="label"><span lang={language}>{[section.number, section.code, section.title].filter(Boolean).join(' ')}</span></Text>
                {fields.map((field) => {
                  const state = states.get(field.id);
                  return state && (
                    <VStack key={field.id} gap={2}>
                      <AnswerField
                        field={field}
                        state={state}
                        answer={answers[field.id]}
                        isChecked={isChecked}
                        entry={entries[field.id] ?? {}}
                        language={language}
                        onEntry={(entry) => setEntries((current) => ({ ...current, [field.id]: entry }))}
                        onAnswer={(answer) => setAnswers((current) => withAnswer(current, field.id, answer))}
                      />
                      {hasContents(field) && <StepContents field={field} files={files} />}
                    </VStack>
                  );
                })}
              </VStack>
            ))}
          </VStack>
        ))}
        {isChecked && data && !isPlaceholderData && (
          <Banner
            role="status"
            status={open > 0 ? 'info' : 'success'}
            container="card"
            title={open > 0 ? t('procedures.stillOpen', { count: open }) : t('procedures.complete')}
          />
        )}
        <HStack gap={2} wrap="wrap">
          <Button label={t('procedures.check')} variant="primary" isDisabled={!data} onClick={() => setIsChecked(true)} />
          <Button label={t('procedures.restart')} variant="ghost" onClick={onRestart} />
        </HStack>
      </VStack>
    </Card>
  );
}

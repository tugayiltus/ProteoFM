import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { stepsOf } from './answers';
import { isOfType, typeOf, type Definition, type Field } from './definition';

/** Gives one text of a section or a question as the reader gets it, by the name that the server gives it, with its language. */
export type ReadPart = (partId: string, name: string, original: string) => { text: string; lang: string | undefined };

/** What an answer has to look like, in one line. */
function rulesOf(t: TFunction, field: Field): string {
  const { isRequired, visibleWhen, requiredWhen } = field;
  const hasLimits = isOfType(field, 'number', 'score');
  return [
    t(`procedures.type.${typeOf(field)}`),
    hasLimits && t('workProcedure.limits', { from: field.minimum, to: field.maximum }),
    isOfType(field, 'number') && field.unit,
    isRequired && t('procedures.part.isRequired'),
    !isRequired && requiredWhen && t('workProcedure.sometimesRequired'),
    visibleWhen && t('workProcedure.sometimesShown'),
  ].filter(Boolean).join(' · ');
}

/** One question to read, without a place for its answer. */
function Question({ field, read }: { field: Field; read: ReadPart }) {
  const { t } = useTranslation();
  const options = isOfType(field, 'singleChoice', 'multipleChoice') ? field.options : [];
  const choices = options.map((option) => read(field.id, `option.${option.id}`, option.label));
  const label = read(field.id, 'label', field.label);
  const instructions = field.instructions && read(field.id, 'instructions', field.instructions);
  return (
    <ListItem
      label={<span lang={label.lang}>{[field.itemCode, label.text].filter(Boolean).join(' ')}</span>}
      description={(
        <VStack gap={1}>
          <Text type="supporting" color="secondary">{rulesOf(t, field)}</Text>
          {instructions && (
            <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}><span lang={instructions.lang}>{instructions.text}</span></Text>
          )}
          {choices.length > 0 && (
            <Text type="supporting">{t('workProcedure.options', { list: choices.map(({ text }) => text).join(', ') })}</Text>
          )}
        </VStack>
      )}
    />
  );
}

/** A published form to read, in the order of the work as on the phone. All questions stand in it, also those that only some answers show. */
export function ProcedureReading({ definition, read }: { definition: Definition; read: ReadPart }) {
  const { t } = useTranslation();
  return (
    <VStack gap={5}>
      {stepsOf(definition.sections).map(({ phase, sections }) => (
        <VStack key={phase} gap={3} role="group" aria-label={t(`procedures.phase.${phase}`)}>
          <Heading level={4} accessibilityLevel={3}>{t(`procedures.phase.${phase}`)}</Heading>
          {sections.map(({ section, fields }) => {
            const { text, lang } = read(section.id, 'title', section.title);
            const name = [section.number, section.code, text].filter(Boolean).join(' ');
            return (
              <VStack key={section.id} gap={1}>
                <Text type="label"><span lang={lang}>{name}</span></Text>
                <List hasDividers aria-label={name}>{fields.map((field) => <Question key={field.id} field={field} read={read} />)}</List>
              </VStack>
            );
          })}
        </VStack>
      ))}
    </VStack>
  );
}

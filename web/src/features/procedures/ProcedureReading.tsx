import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { stepsOf } from './answers';
import { isOfType, typeOf, type Definition, type Field } from './definition';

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
function Question({ field }: { field: Field }) {
  const { t } = useTranslation();
  const options = isOfType(field, 'singleChoice', 'multipleChoice') ? field.options.map(({ label }) => label).join(', ') : '';
  return (
    <ListItem
      label={[field.itemCode, field.label].filter(Boolean).join(' ')}
      description={(
        <VStack gap={1}>
          <Text type="supporting" color="secondary">{rulesOf(t, field)}</Text>
          {field.instructions && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{field.instructions}</Text>}
          {options && <Text type="supporting">{t('workProcedure.options', { list: options })}</Text>}
        </VStack>
      )}
    />
  );
}

/** A published form to read, in the order of the work as on the phone. All questions stand in it, also those that only some answers show. */
export function ProcedureReading({ definition }: { definition: Definition }) {
  const { t } = useTranslation();
  return (
    <VStack gap={5}>
      {stepsOf(definition.sections).map(({ phase, sections }) => (
        <VStack key={phase} gap={3} role="group" aria-label={t(`procedures.phase.${phase}`)}>
          <Heading level={4} accessibilityLevel={3}>{t(`procedures.phase.${phase}`)}</Heading>
          {sections.map(({ section, fields }) => {
            const name = [section.number, section.code, section.title].filter(Boolean).join(' ');
            return (
              <VStack key={section.id} gap={1}>
                <Text type="label">{name}</Text>
                <List hasDividers aria-label={name}>{fields.map((field) => <Question key={field.id} field={field} />)}</List>
              </VStack>
            );
          })}
        </VStack>
      ))}
    </VStack>
  );
}

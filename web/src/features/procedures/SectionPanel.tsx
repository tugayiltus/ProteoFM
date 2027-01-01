import { createReorderable } from '@astryxdesign/core';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { oneOf } from '../assets/assets';
import { FaultNote } from './FaultNote';
import { RemoveButton } from './RemoveButton';
import { allFields, FIELD_TYPES, MAX_FIELDS, move, newField, typeOf, type Definition, type Section } from './definition';
import type { ProcedureFault } from './faults';
import { limited, LONGEST } from './textLimits';
import { useFocusOnVisit } from './useFocusOnVisit';
import { useRemovalQuestion } from './useRemovalQuestion';

interface Props {
  section: Section;
  definition: Definition;
  chosen: string | null;
  faults: ProcedureFault[];
  visit: number;
  /** Grows when the focus goes to the button that adds a field. */
  addVisit: number;
  onChange: (section: Section) => void;
  onChoose: (fieldId: string) => void;
  onRemove: () => void;
}

/** The open section: its title and its fields in their order. */
export function SectionPanel({ section, definition, chosen, faults, visit, addVisit, onChange, onChoose, onRemove }: Props) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const [type, setType] = useState<(typeof FIELD_TYPES)[number]>('text');
  const { fields } = section;
  const questionOf = useRemovalQuestion(definition);
  const isFull = allFields(definition).length >= MAX_FIELDS;
  const add = () => {
    // A new field belongs to the same stage as the one before it.
    const field = newField(type, fields.at(-1)?.phase ?? 'Work');
    onChange({ ...section, fields: [...fields, field] });
    onChoose(field.id);
  };
  const reorderable = createReorderable({ onReorder: ({ key, to }) => onChange({ ...section, fields: move(fields, key, to) }) });
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>
        {t('procedures.sectionTitle', { name: section.title.trim() || t('procedures.unnamedSection') })}
      </Heading>
      <FaultNote faults={faults.filter(({ sectionId, fieldId }) => sectionId === section.id && !fieldId)} />
      <TextInput
        label={t('procedures.part.title')}
        {...limited({ value: section.title, onChange: (title) => onChange({ ...section, title }) }, LONGEST.label)}
        isRequired
      />
      <HStack gap={3} wrap="wrap">
        {(['number', 'code'] as const).map((part) => (
          <TextInput
            key={part}
            label={t(`procedures.part.${part}`)}
            description={t('procedures.printedHelp')}
            {...limited({ value: section[part] ?? '', onChange: (text) => onChange({ ...section, [part]: text || null }) }, LONGEST.itemCode)}
          />
        ))}
      </HStack>
      {fields.length > 0 && (
        <List aria-label={t('procedures.fields')} hasDividers reorderable={reorderable}>
          {fields.map((field) => (
            <ListItem
              key={field.id}
              itemKey={field.id}
              label={field.label.trim() || t('procedures.unnamedField')}
              description={<Text type="supporting">{[
                field.itemCode, t(`procedures.type.${typeOf(field)}`), t(`procedures.phase.${field.phase}`), field.isRequired && t('procedures.part.isRequired'),
              ].filter(Boolean).join(' · ')}</Text>}
              isSelected={field.id === chosen}
              onClick={() => onChoose(field.id)}
              {...(faults.some(({ fieldId }) => fieldId === field.id) && { endContent: <Badge variant="warning" label={t('procedures.fault')} /> })}
            />
          ))}
        </List>
      )}
      <HStack gap={3} vAlign="end" wrap="wrap">
        <Selector
          label={t('procedures.newType')}
          value={type}
          options={FIELD_TYPES.map((value) => ({ value, label: t(`procedures.type.${value}`) }))}
          onChange={(value) => setType(oneOf(FIELD_TYPES, value) ?? type)}
        />
        <Button ref={addButton} label={t('procedures.addField')} isDisabled={isFull} onClick={add} />
        <RemoveButton
          label={t('procedures.removeSection')}
          name={section.title.trim() || t('procedures.unnamedSection')}
          question={questionOf({ fieldIds: fields.map(({ id }) => id), count: fields.length })}
          onRemove={onRemove}
        />
      </HStack>
      {isFull && <Text type="supporting" color="secondary">{t('procedures.fullFields', { count: MAX_FIELDS })}</Text>}
    </VStack>
  );
}

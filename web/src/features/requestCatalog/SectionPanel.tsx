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
import { RemoveButton } from './RemoveButton';
import type { DraftFault } from './draftFaults';
import { FaultNote } from './faults';
import {
  allFields, FIELD_TYPES, LONGEST, MAX_FIELDS, MAX_SECTIONS, moveTo, newField, newSection, typeOf, type FormDefinition, type FormSection,
} from './form';
import { useFocusOnVisit } from './useFocusOnVisit';

interface ListProps {
  definition: FormDefinition;
  chosen: string | null;
  faults: DraftFault[];
  /** Grows when the focus goes to the button that adds a section. */
  addVisit: number;
  onChange: (definition: FormDefinition) => void;
  onChoose: (id: string) => void;
}

/** The sections in their order. A handle moves them by dragging, and by keyboard with words for a screen reader. */
export function SectionList({ definition, chosen, faults, addVisit, onChange, onChoose }: ListProps) {
  const { t } = useTranslation();
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const { sections } = definition;
  const put = (next: FormSection[]) => onChange({ ...definition, sections: next });
  const hasFault = ({ id, fields }: FormSection) => faults.some((fault) => fault.sectionId === id || fields.some((field) => field.id === fault.fieldId));
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('requestCatalog.sections')}</Heading>
      {sections.length > 0 && (
        <List
          aria-label={t('requestCatalog.sections')}
          hasDividers
          reorderable={createReorderable({ onReorder: ({ key, to }) => put(moveTo(sections, key, to)) })}
        >
          {sections.map((section) => (
            <ListItem
              key={section.id}
              itemKey={section.id}
              label={section.title.trim() || t('requestCatalog.unnamedSection')}
              description={<Text type="supporting">{t('requestCatalog.fieldCount', { count: section.fields.length })}</Text>}
              isSelected={section.id === chosen}
              onClick={() => onChoose(section.id)}
              {...(hasFault(section) && { endContent: <Badge variant="warning" label={t('requestCatalog.fault')} /> })}
            />
          ))}
        </List>
      )}
      <HStack>
        <Button
          ref={addButton}
          label={t('requestCatalog.addSection')}
          isDisabled={sections.length >= MAX_SECTIONS}
          onClick={() => {
            const section = newSection();
            put([...sections, section]);
            onChoose(section.id);
          }}
        />
      </HStack>
    </VStack>
  );
}

interface PanelProps {
  section: FormSection;
  definition: FormDefinition;
  chosen: string | null;
  faults: DraftFault[];
  visit: number;
  /** Grows when the focus goes to the button that adds a field. */
  addVisit: number;
  onChange: (section: FormSection) => void;
  onChoose: (fieldId: string) => void;
  onRemove: () => void;
}

/** The open section: its title and its fields in their order. */
export function SectionPanel({ section, definition, chosen, faults, visit, addVisit, onChange, onChoose, onRemove }: PanelProps) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const [type, setType] = useState<(typeof FIELD_TYPES)[number]>('text');
  const { fields } = section;
  const name = section.title.trim() || t('requestCatalog.unnamedSection');
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('requestCatalog.sectionTitle', { name })}</Heading>
      <FaultNote faults={faults.filter(({ sectionId, fieldId }) => sectionId === section.id && !fieldId)} />
      <TextInput
        label={t('requestCatalog.part.title')} value={section.title} isRequired
        onChange={(title) => onChange({ ...section, title: title.slice(0, LONGEST.label) })}
      />
      {fields.length > 0 && (
        <List
          aria-label={t('requestCatalog.fields')}
          hasDividers
          reorderable={createReorderable({ onReorder: ({ key, to }) => onChange({ ...section, fields: moveTo(fields, key, to) }) })}
        >
          {fields.map((field) => (
            <ListItem
              key={field.id}
              itemKey={field.id}
              label={field.label.trim() || t('requestCatalog.unnamedField')}
              description={<Text type="supporting">{[
                t(`requestCatalog.type.${typeOf(field)}`), field.isRequired && t('requestCatalog.part.isRequired'), field.visibleWhen && t('requestCatalog.hasCondition'),
              ].filter(Boolean).join(' · ')}</Text>}
              isSelected={field.id === chosen}
              onClick={() => onChoose(field.id)}
              {...(faults.some(({ fieldId }) => fieldId === field.id) && { endContent: <Badge variant="warning" label={t('requestCatalog.fault')} /> })}
            />
          ))}
        </List>
      )}
      <HStack gap={3} vAlign="end" wrap="wrap">
        <Selector
          label={t('requestCatalog.newType')}
          value={type}
          options={FIELD_TYPES.map((value) => ({ value, label: t(`requestCatalog.type.${value}`) }))}
          onChange={(value) => setType(oneOf(FIELD_TYPES, value) ?? type)}
        />
        <Button
          ref={addButton}
          label={t('requestCatalog.addField')}
          isDisabled={allFields(definition).length >= MAX_FIELDS}
          onClick={() => {
            const field = newField(type);
            onChange({ ...section, fields: [...fields, field] });
            onChoose(field.id);
          }}
        />
        <RemoveButton
          label={t('requestCatalog.removeSection')} name={name} definition={definition} fieldIds={fields.map(({ id }) => id)} isSection
          onRemove={onRemove}
        />
      </HStack>
    </VStack>
  );
}

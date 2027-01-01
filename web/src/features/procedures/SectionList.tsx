import { createReorderable } from '@astryxdesign/core';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { MAX_SECTIONS, move, newSection, type Definition } from './definition';
import type { ProcedureFault } from './faults';
import { useFocusOnVisit } from './useFocusOnVisit';

interface Props {
  definition: Definition;
  chosen: string | null;
  faults: ProcedureFault[];
  /** Grows when the focus goes to the button that adds a section. */
  addVisit: number;
  onChange: (definition: Definition) => void;
  onChoose: (id: string) => void;
}

/** The sections in their order. A handle moves them by dragging, and by keyboard with words for a screen reader. */
export function SectionList({ definition, chosen, faults, addVisit, onChange, onChoose }: Props) {
  const { t } = useTranslation();
  const { sections } = definition;
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const add = () => {
    const section = newSection();
    onChange({ ...definition, sections: [...sections, section] });
    onChoose(section.id);
  };
  const reorderable = createReorderable({ onReorder: ({ key, to }) => onChange({ ...definition, sections: move(sections, key, to) }) });
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('procedures.sections')}</Heading>
      {sections.length > 0 && (
        <List aria-label={t('procedures.sections')} hasDividers reorderable={reorderable}>
          {sections.map((section) => {
            const hasFault = faults.some(({ sectionId, fieldId }) => sectionId === section.id || section.fields.some(({ id }) => id === fieldId));
            return (
              <ListItem
                key={section.id}
                itemKey={section.id}
                label={section.title.trim() || t('procedures.unnamedSection')}
                description={<Text type="supporting">{t('procedures.fieldCount', { count: section.fields.length })}</Text>}
                isSelected={section.id === chosen}
                onClick={() => onChoose(section.id)}
                {...(hasFault && { endContent: <Badge variant="warning" label={t('procedures.fault')} /> })}
              />
            );
          })}
        </List>
      )}
      <HStack>
        <Button ref={addButton} label={t('procedures.addSection')} isDisabled={sections.length >= MAX_SECTIONS} onClick={add} />
      </HStack>
    </VStack>
  );
}

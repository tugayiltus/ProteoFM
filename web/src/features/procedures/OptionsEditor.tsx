import { createReorderable } from '@astryxdesign/core';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { RemoveButton } from './RemoveButton';
import { MAX_OPTIONS, move, newOption, replace, type ChoiceOption } from './definition';
import { limited, LONGEST } from './textLimits';
import { useFocusAfterRemoval } from './useFocusAfterRemoval';

interface Props {
  options: ChoiceOption[];
  /** What to ask before an option is removed, or null. */
  questionOf: (id: string) => string | null;
  onChange: (options: ChoiceOption[]) => void;
}

/** The options of a choice. The upper part writes them, the list below it sorts them. */
export function OptionsEditor({ options, questionOf, onChange }: Props) {
  const { t } = useTranslation();
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval();
  const reorderable = createReorderable({ onReorder: ({ key, to }) => onChange(move(options, key, to)) });
  return (
    <VStack gap={3} role="group" aria-label={t('procedures.part.options')}>
      {options.map((option, index) => (
        <HStack key={option.id} gap={2} vAlign="end">
          <TextInput
            ref={partOf(option.id)}
            label={t('procedures.option', { number: index + 1 })}
            {...limited({ value: option.label, onChange: (label) => onChange(replace(options, { ...option, label })) }, LONGEST.label)}
            isRequired
          />
          <RemoveButton
            label={t('procedures.removeOption', { name: option.label.trim() || index + 1 })}
            name={option.label.trim() || t('procedures.option', { number: index + 1 })}
            question={questionOf(option.id)}
            onRemove={() => {
              onChange(options.filter(({ id }) => id !== option.id));
              onRemoved(options.map(({ id }) => id), index);
            }}
          >
            {t('common.remove')}
          </RemoveButton>
        </HStack>
      ))}
      <HStack>
        <Button ref={addButton} label={t('procedures.addOption')} isDisabled={options.length >= MAX_OPTIONS} onClick={() => onChange([...options, newOption()])} />
      </HStack>
      {options.length > 1 && (
        <>
          <Text type="label">{t('procedures.optionOrder')}</Text>
          <List aria-label={t('procedures.optionOrder')} density="compact" reorderable={reorderable}>
            {options.map((option, index) => (
              <ListItem key={option.id} itemKey={option.id} label={option.label.trim() || t('procedures.option', { number: index + 1 })} />
            ))}
          </List>
        </>
      )}
    </VStack>
  );
}

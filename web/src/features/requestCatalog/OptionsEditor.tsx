import { createReorderable } from '@astryxdesign/core';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { RemoveButton } from './RemoveButton';
import { LONGEST, MAX_OPTIONS, moveTo, newOption, replaceById, type FormDefinition, type OfType } from './form';
import { useFocusAfterRemoval } from './useFocusAfterRemoval';

type Choice = OfType<'singleChoice'> | OfType<'multipleChoice'>;
interface Props { field: Choice; definition: FormDefinition; onChange: (field: Choice) => void }

/** The options of a choice. The upper part writes them, the list below it sorts them. */
export function OptionsEditor({ field, definition, onChange }: Props) {
  const { t } = useTranslation();
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval();
  const { options } = field;
  const put = (next: typeof options) => onChange({ ...field, options: next });
  const nameOf = (label: string, index: number) => label.trim() || t('requestCatalog.option', { number: index + 1 });
  return (
    <VStack gap={3} role="group" aria-label={t('requestCatalog.options')}>
      {options.map((option, index) => (
        <HStack key={option.id} gap={2} vAlign="end" wrap="wrap">
          <TextInput
            ref={partOf(option.id)}
            label={t('requestCatalog.option', { number: index + 1 })}
            value={option.label}
            onChange={(label) => put(replaceById(options, { ...option, label: label.slice(0, LONGEST.label) }))}
            isRequired
          />
          <RemoveButton
            label={t('requestCatalog.removeOption', { name: nameOf(option.label, index) })}
            name={nameOf(option.label, index)}
            definition={definition}
            fieldIds={[field.id]}
            optionId={option.id}
            onRemove={() => {
              put(options.filter(({ id }) => id !== option.id));
              onRemoved(options.map(({ id }) => id), index);
            }}
          />
        </HStack>
      ))}
      <HStack>
        <Button ref={addButton} label={t('requestCatalog.addOption')} isDisabled={options.length >= MAX_OPTIONS} onClick={() => put([...options, newOption()])} />
      </HStack>
      {options.length > 1 && (
        <>
          <Text type="label">{t('requestCatalog.optionOrder')}</Text>
          <List
            aria-label={t('requestCatalog.optionOrder')}
            density="compact"
            reorderable={createReorderable({ onReorder: ({ key, to }) => put(moveTo(options, key, to)) })}
          >
            {options.map(({ id, label }, index) => <ListItem key={id} itemKey={id} label={nameOf(label, index)} />)}
          </List>
        </>
      )}
    </VStack>
  );
}

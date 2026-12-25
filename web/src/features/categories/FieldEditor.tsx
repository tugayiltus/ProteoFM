import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Heading } from '@astryxdesign/core/Heading';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { FieldRow } from './attributes';

const GROUPS = ['Physical', 'Functional'] as const;
const TYPES = ['Text', 'Number', 'Boolean', 'Date', 'Choice'] as const;

export type FieldPart = 'label' | 'unit' | 'options';
export type FieldErrors = Partial<Record<FieldPart, 'required' | 'too_long' | 'invalid'>>;

interface Props {
  row: FieldRow;
  position: number;
  isLast: boolean;
  errors: FieldErrors;
  onChange: (change: Partial<FieldRow>) => void;
  onMove: (by: -1 | 1) => void;
  onRemove: () => void;
}

/** One field of a category. */
export function FieldEditor({ row, position, isLast, errors, onChange, onMove, onRemove }: Props) {
  const { t } = useTranslation();
  const title = useId();
  const name = row.label.trim() || t('categories.fieldNumber', { number: position + 1 });
  const status = (part: FieldPart) => {
    const error = errors[part];
    return error && { status: { type: 'error' as const, message: t(`fieldError.${error}`) } };
  };
  return (
    <VStack gap={3} role="group" aria-labelledby={title}>
      <HStack gap={2} hAlign="between" vAlign="center">
        <Heading level={4} accessibilityLevel={3} id={title}>{name}</Heading>
        <MoreMenu
          label={t('people.actionsFor', { name })}
          items={[
            ...(position > 0 ? [{ label: t('categories.moveUp'), onClick: () => onMove(-1) }] : []),
            ...(isLast ? [] : [{ label: t('categories.moveDown'), onClick: () => onMove(1) }]),
            { label: t('common.remove'), onClick: onRemove },
          ]}
        />
      </HStack>
      <TextInput
        label={t('categories.label')}
        value={row.label}
        onChange={(label) => onChange({ label })}
        isRequired
        hasAutoFocus={row.key === null}
        {...status('label')}
      />
      <Selector
        label={t('categories.group')}
        options={GROUPS.map((value) => ({ value, label: t(`categories.${value}`) }))}
        value={row.group}
        onChange={(value) => onChange({ group: GROUPS.find((group) => group === value) ?? row.group })}
      />
      <Selector
        label={t('categories.type')}
        options={TYPES.map((value) => ({ value, label: t(`categories.${value}`) }))}
        value={row.type}
        onChange={(value) => onChange({ type: TYPES.find((type) => type === value) ?? row.type })}
      />
      {row.type === 'Number' && (
        <TextInput label={t('categories.unit')} value={row.unit} onChange={(unit) => onChange({ unit })} hasAutoCorrect={false} {...status('unit')} />
      )}
      {row.type === 'Choice' && (
        <TextArea
          label={t('categories.options')}
          description={t('categories.optionsHelp')}
          value={row.options}
          onChange={(options) => onChange({ options })}
          isRequired
          {...status('options')}
        />
      )}
      <CheckboxInput label={t('categories.required')} value={row.isRequired} onChange={(isRequired) => onChange({ isRequired })} />
    </VStack>
  );
}

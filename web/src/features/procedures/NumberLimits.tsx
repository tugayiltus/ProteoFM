import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { isOfType, MAX_PRECISION, type FieldOf } from './definition';
import { limited, LONGEST } from './textLimits';

type Measured = FieldOf<'number'> | FieldOf<'score'>;

/** The limits that refuse an answer, and beside them the range that is expected and only marks one. */
export function NumberLimits({ field, onChange }: { field: Measured; onChange: (field: Measured) => void }) {
  const { t } = useTranslation();
  const isWhole = isOfType(field, 'score');
  const { minimum, maximum, expected } = field;
  return (
    <VStack gap={4}>
      {isOfType(field, 'number') && (
        <HStack gap={3} wrap="wrap">
          <TextInput label={t('categories.unit')} {...limited({ value: field.unit, onChange: (unit) => onChange({ ...field, unit }) }, LONGEST.unit)} />
          <EditorNumberInput
            label={t('procedures.precision')}
            value={field.precision}
            min={0}
            max={MAX_PRECISION}
            isIntegerOnly
            onChange={(precision) => onChange({ ...field, precision })}
          />
        </HStack>
      )}
      <HStack gap={3} wrap="wrap">
        <EditorNumberInput
          label={t('procedures.minimum')} value={minimum} isIntegerOnly={isWhole}
          onChange={(value) => onChange({ ...field, minimum: value })}
        />
        <EditorNumberInput
          label={t('procedures.maximum')} value={maximum} isIntegerOnly={isWhole}
          onChange={(value) => onChange({ ...field, maximum: value })}
        />
      </HStack>
      <CheckboxInput
        label={t('procedures.hasExpected')}
        description={t('procedures.expectedHelp')}
        value={Boolean(expected)}
        onChange={(isOn) => onChange({ ...field, expected: isOn ? { minimum, maximum } : null })}
      />
      {expected && (
        <HStack gap={3} wrap="wrap">
          <EditorNumberInput
            label={t('procedures.expectedFrom')} value={expected.minimum} isIntegerOnly={isWhole}
            onChange={(value) => onChange({ ...field, expected: { ...expected, minimum: value } })}
          />
          <EditorNumberInput
            label={t('procedures.expectedTo')} value={expected.maximum} isIntegerOnly={isWhole}
            onChange={(value) => onChange({ ...field, expected: { ...expected, maximum: value } })}
          />
        </HStack>
      )}
    </VStack>
  );
}

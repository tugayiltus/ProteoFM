import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { MAX_FILE_SIZE } from '../files/files';
import { ConditionEditor } from './ConditionEditor';
import { OptionsEditor } from './OptionsEditor';
import { RemoveButton } from './RemoveButton';
import type { DraftFault } from './draftFaults';
import { FaultNote } from './faults';
import { fieldsBefore, isOfType, LONGEST, MAX_PRECISION, STORED_TYPES, typeOf, type FormDefinition, type FormField, type OfType } from './form';
import { useFocusOnVisit } from './useFocusOnVisit';

const MEGABYTE = 1024 * 1024;

type Measured = OfType<'number'> | OfType<'score'>;

/** The limits that refuse an answer, and the expected range that conditions can ask for. */
function NumberLimits({ field, onChange }: { field: Measured; onChange: (field: Measured) => void }) {
  const { t } = useTranslation();
  const { minimum, maximum, expected } = field;
  const isIntegerOnly = isOfType(field, 'score');
  return (
    <VStack gap={4}>
      {isOfType(field, 'number') && (
        <HStack gap={3} wrap="wrap">
          <TextInput label={t('categories.unit')} value={field.unit} onChange={(unit) => onChange({ ...field, unit: unit.slice(0, LONGEST.unit) })} />
          <EditorNumberInput
            label={t('requestCatalog.precision')} value={field.precision} min={0} max={MAX_PRECISION} isIntegerOnly
            onChange={(precision) => onChange({ ...field, precision })}
          />
        </HStack>
      )}
      <HStack gap={3} wrap="wrap">
        <EditorNumberInput
          label={t('requestCatalog.minimum')} value={minimum} isIntegerOnly={isIntegerOnly}
          onChange={(value) => onChange({ ...field, minimum: value })}
        />
        <EditorNumberInput
          label={t('requestCatalog.maximum')} value={maximum} isIntegerOnly={isIntegerOnly}
          onChange={(value) => onChange({ ...field, maximum: value })}
        />
      </HStack>
      <CheckboxInput
        label={t('requestCatalog.hasExpected')}
        description={t('requestCatalog.expectedHelp')}
        value={Boolean(expected)}
        onChange={(isOn) => onChange({ ...field, expected: isOn ? { minimum, maximum } : null })}
      />
      {expected && (
        <HStack gap={3} wrap="wrap">
          <EditorNumberInput
            label={t('requestCatalog.expectedFrom')} value={expected.minimum} isIntegerOnly={isIntegerOnly}
            onChange={(value) => onChange({ ...field, expected: { ...expected, minimum: value } })}
          />
          <EditorNumberInput
            label={t('requestCatalog.expectedTo')} value={expected.maximum} isIntegerOnly={isIntegerOnly}
            onChange={(value) => onChange({ ...field, expected: { ...expected, maximum: value } })}
          />
        </HStack>
      )}
    </VStack>
  );
}

type WithFile = OfType<'photo'> | OfType<'signature'> | OfType<'file'>;

/** Which files answer the field, and how large one may be. */
function FileRules({ field, onChange }: { field: WithFile; onChange: (field: WithFile) => void }) {
  const { t } = useTranslation();
  const types = [...STORED_TYPES, ...field.contentTypes.filter((type) => !STORED_TYPES.includes(type))];
  return (
    <VStack gap={4}>
      <CheckboxList label={t('requestCatalog.fileTypes')} value={field.contentTypes} onChange={(contentTypes) => onChange({ ...field, contentTypes })}>
        {types.map((type) => <CheckboxListItem key={type} value={type} label={type.slice(type.indexOf('/') + 1).toUpperCase()} />)}
      </CheckboxList>
      <EditorNumberInput
        label={t('requestCatalog.largestFile')} value={field.largestBytes / MEGABYTE} min={1} max={MAX_FILE_SIZE / MEGABYTE} units="MB"
        onChange={(size) => onChange({ ...field, largestBytes: Math.round(size * MEGABYTE) })}
      />
    </VStack>
  );
}

interface Props {
  field: FormField;
  sectionId: string;
  definition: FormDefinition;
  faults: DraftFault[];
  /** Grows each time somebody is led here. */
  visit: number;
  onChange: (field: FormField) => void;
  onMove: (sectionId: string) => void;
  onRemove: () => void;
}

/** Everything about one field. The draft as a whole is saved at the top of the page. */
export function FieldPanel({ field, sectionId, definition, faults, visit, onChange, onMove, onRemove }: Props) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const known = { fields: fieldsBefore(definition, field), definition };
  const name = field.label.trim() || t('requestCatalog.unnamedField');
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('requestCatalog.fieldTitle', { name })}</Heading>
      <Text type="supporting" color="secondary">{t(`requestCatalog.type.${typeOf(field)}`)}</Text>
      <FaultNote faults={faults} />
      <TextInput
        label={t('requestCatalog.part.label')} value={field.label} isRequired
        onChange={(label) => onChange({ ...field, label: label.slice(0, LONGEST.label) })}
      />
      <TextArea
        label={t('requestCatalog.part.instructions')} maxLength={LONGEST.instructions} value={field.instructions ?? ''}
        onChange={(text) => onChange({ ...field, instructions: text.slice(0, LONGEST.instructions) || null })}
      />
      {definition.sections.length > 1 && (
        <Selector
          label={t('requestCatalog.part.section')}
          value={sectionId}
          options={definition.sections.map(({ id, title }) => ({ value: id, label: title.trim() || t('requestCatalog.unnamedSection') }))}
          onChange={onMove}
        />
      )}
      {isOfType(field, 'number', 'score') && <NumberLimits field={field} onChange={onChange} />}
      {isOfType(field, 'singleChoice', 'multipleChoice') && <OptionsEditor field={field} definition={definition} onChange={onChange} />}
      {isOfType(field, 'photo', 'signature', 'file') && <FileRules field={field} onChange={onChange} />}
      <CheckboxInput
        label={t('requestCatalog.part.isRequired')}
        value={field.isRequired ?? false}
        onChange={(isRequired) => onChange({ ...field, isRequired })}
      />
      <ConditionEditor
        {...known}
        label={t('requestCatalog.part.visibleWhen')}
        none={t('requestCatalog.alwaysVisible')}
        condition={field.visibleWhen}
        onChange={(visibleWhen) => onChange({ ...field, visibleWhen })}
      />
      {/* A field that is always required needs no condition for it. One that is there already stays in sight. */}
      {(!field.isRequired || field.requiredWhen) && (
        <ConditionEditor
          {...known}
          label={t('requestCatalog.part.requiredWhen')}
          none={t('requestCatalog.neverRequired')}
          condition={field.requiredWhen}
          onChange={(requiredWhen) => onChange({ ...field, requiredWhen })}
        />
      )}
      <HStack>
        <RemoveButton label={t('requestCatalog.removeField')} name={name} definition={definition} fieldIds={[field.id]} onRemove={onRemove} />
      </HStack>
    </VStack>
  );
}

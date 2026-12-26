import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { oneOf } from '../assets/assets';
import { ConditionEditor } from './ConditionEditor';
import { FaultNote } from './FaultNote';
import { FileRules } from './FileRules';
import { NumberLimits } from './NumberLimits';
import { OptionsEditor } from './OptionsEditor';
import { RemoveButton } from './RemoveButton';
import { fieldsBefore, isOfType, PHASES, typeOf, type Definition, type Field, type Section } from './definition';
import type { ProcedureFault } from './faults';
import { limited, LONGEST } from './textLimits';
import { useFocusOnVisit } from './useFocusOnVisit';
import { useRemovalQuestion } from './useRemovalQuestion';

interface Props {
  field: Field;
  section: Section;
  definition: Definition;
  faults: ProcedureFault[];
  visit: number;
  onChange: (field: Field) => void;
  onMove: (sectionId: string) => void;
  onRemove: () => void;
}

/** Everything about one field. Changes count at once; the draft as a whole is saved at the top of the page. */
export function FieldPanel({ field, section, definition, faults, visit, onChange, onMove, onRemove }: Props) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const before = fieldsBefore(definition, field);
  const questionOf = useRemovalQuestion(definition);
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>
        {t('procedures.fieldTitle', { name: field.label.trim() || t('procedures.unnamedField') })}
      </Heading>
      <Text type="supporting" color="secondary">{t(`procedures.type.${typeOf(field)}`)}</Text>
      {isOfType(field, 'picture') && <Text>{t('procedures.noPictures')}</Text>}
      <FaultNote faults={faults} />
      <TextInput label={t('procedures.part.label')} {...limited({ value: field.label, onChange: (label) => onChange({ ...field, label }) }, LONGEST.label)} isRequired />
      <TextInput
        label={t('procedures.part.itemCode')}
        description={t('procedures.itemCodeHelp')}
        {...limited({ value: field.itemCode ?? '', onChange: (itemCode) => onChange({ ...field, itemCode: itemCode || null }) }, LONGEST.itemCode)}
      />
      <TextArea
        label={t('procedures.part.instructions')}
        maxLength={LONGEST.instructions}
        {...limited({
          value: field.instructions ?? '',
          onChange: (instructions) => onChange({ ...field, instructions: instructions || null }),
        }, LONGEST.instructions)}
      />
      <Selector
        label={t('procedures.part.phase')}
        value={field.phase}
        options={PHASES.map((value) => ({ value, label: t(`procedures.phase.${value}`) }))}
        onChange={(value) => onChange({ ...field, phase: oneOf(PHASES, value) ?? field.phase })}
      />
      {definition.sections.length > 1 && (
        <Selector
          label={t('procedures.part.section')}
          value={section.id}
          options={definition.sections.map(({ id, title }) => ({ value: id, label: title.trim() || t('procedures.unnamedSection') }))}
          onChange={onMove}
        />
      )}
      {isOfType(field, 'number', 'score') && <NumberLimits field={field} onChange={onChange} />}
      {isOfType(field, 'singleChoice', 'multipleChoice') && (
        <OptionsEditor
          options={field.options}
          questionOf={(optionId) => questionOf({ fieldIds: [field.id], optionId })}
          onChange={(options) => onChange({ ...field, options })}
        />
      )}
      {isOfType(field, 'photo', 'signature', 'sound', 'file') && <FileRules field={field} onChange={onChange} />}
      <CheckboxInput
        label={t('procedures.part.isRequired')}
        value={field.isRequired ?? false}
        onChange={(isRequired) => onChange({ ...field, isRequired })}
      />
      <ConditionEditor
        label={t('procedures.part.visibleWhen')}
        none={t('procedures.alwaysVisible')}
        condition={field.visibleWhen ?? null}
        fields={before}
        all={definition}
        onChange={(visibleWhen) => onChange({ ...field, visibleWhen })}
      />
      {/* A field that is always required needs no condition for it. One that is there already stays in sight. */}
      {(!field.isRequired || field.requiredWhen) && (
        <ConditionEditor
          label={t('procedures.part.requiredWhen')}
          none={t('procedures.neverRequired')}
          condition={field.requiredWhen ?? null}
          fields={before}
          all={definition}
          onChange={(requiredWhen) => onChange({ ...field, requiredWhen })}
        />
      )}
      <HStack>
        <RemoveButton
          label={t('procedures.removeField')}
          name={field.label.trim() || t('procedures.unnamedField')}
          question={questionOf({ fieldIds: [field.id] })}
          onRemove={onRemove}
        />
      </HStack>
    </VStack>
  );
}

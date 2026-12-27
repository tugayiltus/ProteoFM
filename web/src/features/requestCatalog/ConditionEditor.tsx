import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { Ref } from 'react';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { oneOf } from '../assets/assets';
import { conditionOf, groupOf, isGroup, keyOf, replaceCondition, ruleFor, testOf, testsFor, TESTS, type Condition, type Group, type Rule } from './conditions';
import { allFields, isOfType, MAX_DEPTH, type FormDefinition, type FormField } from './form';
import { useFocusAfterRemoval } from './useFocusAfterRemoval';

const MODES = ['all', 'any'] as const satisfies readonly Group['type'][];

interface Known {
  /** The fields that a rule can ask for: those before the field with the condition. */
  fields: FormField[];
  definition: FormDefinition;
}

interface RuleProps {
  rule: Rule;
  /** The place among the conditions beside it, from 1. */
  number: number;
  known: Known;
  ref: Ref<HTMLElement>;
  onChange: (rule: Rule) => void;
  onRemove: () => void;
}

/** One question about one earlier answer. */
function RuleEditor({ rule, number, known: { fields, definition }, ref, onChange, onRemove }: RuleProps) {
  const { t } = useTranslation();
  const asked = allFields(definition).find(({ id }) => id === rule.fieldId);
  // A field that no longer fits stays in sight, so that the fault can be understood and put right.
  const offered = asked && !fields.includes(asked) ? [...fields, asked] : fields;
  const test = testOf(rule);
  const tests = asked ? testsFor(asked) : [];
  const chooseField = (id: string) => {
    const field = offered.find((one) => one.id === id);
    if (field) {
      onChange(ruleFor(field, testsFor(field).includes(test) ? test : 'answered'));
    }
  };
  const chooseTest = (value: string) => {
    const next = oneOf(TESTS, value);
    if (asked && next) {
      onChange(ruleFor(asked, next, rule.type === 'number' ? rule.value : 0));
    }
  };
  return (
    <HStack gap={2} wrap="wrap" vAlign="end" ref={ref} tabIndex={-1} role="group" aria-label={t('requestCatalog.rule.name', { number })}>
      <Selector
        label={t('requestCatalog.rule.field')}
        {...(asked && { value: asked.id })}
        placeholder={t('requestCatalog.rule.lostField')}
        options={offered.map(({ id, label }) => ({ value: id, label: label.trim() || t('requestCatalog.unnamedField') }))}
        onChange={chooseField}
      />
      <Selector
        label={t('requestCatalog.rule.test')}
        value={test}
        options={(tests.includes(test) ? tests : [...tests, test]).map((value) => ({ value, label: t(`requestCatalog.test.${value}`) }))}
        onChange={chooseTest}
      />
      {rule.type === 'option' && asked && isOfType(asked, 'singleChoice', 'multipleChoice') && (
        <Selector
          label={t('requestCatalog.rule.option')}
          {...(asked.options.some(({ id }) => id === rule.optionId) && { value: rule.optionId })}
          placeholder={t('requestCatalog.rule.lostOption')}
          options={asked.options.map(({ id, label }, index) => ({ value: id, label: label.trim() || t('requestCatalog.option', { number: index + 1 }) }))}
          onChange={(optionId) => onChange({ ...rule, optionId })}
        />
      )}
      {rule.type === 'number' && (
        <EditorNumberInput label={t('requestCatalog.rule.value')} value={rule.value} onChange={(value) => onChange({ ...rule, value })} />
      )}
      <Button label={t('requestCatalog.rule.remove')} variant="ghost" onClick={onRemove}>{t('common.remove')}</Button>
    </HStack>
  );
}

function GroupEditor({ group, known, depth, onChange }: { group: Group; known: Known; depth: number; onChange: (group: Group) => void }) {
  const { t } = useTranslation();
  const { type, conditions } = group;
  const [first] = known.fields;
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval();
  const put = (next: Condition[]) => onChange({ type, conditions: next });
  const remove = (index: number) => {
    put(conditions.filter((_, at) => at !== index));
    onRemoved(conditions.map(keyOf), index);
  };
  return (
    <VStack gap={3}>
      {conditions.length > 1 && (
        <Selector
          label={t('requestCatalog.rule.mode')}
          value={type}
          options={MODES.map((value) => ({ value, label: t(`requestCatalog.rule.${value}`) }))}
          onChange={(value) => onChange({ type: oneOf(MODES, value) ?? type, conditions })}
        />
      )}
      {conditions.map((condition, index) => {
        const key = keyOf(condition);
        return isGroup(condition) ? (
          <Card key={key} variant="muted">
            <VStack ref={partOf(key)} tabIndex={-1} role="group" aria-label={t('requestCatalog.rule.groupName', { number: index + 1 })}>
              <GroupEditor
                group={groupOf(condition)}
                known={known}
                depth={depth + 1}
                onChange={(next) => (next.conditions.length > 0 ? put(replaceCondition(conditions, condition, next)) : remove(index))}
              />
            </VStack>
          </Card>
        ) : (
          <RuleEditor
            key={key}
            rule={condition}
            number={index + 1}
            known={known}
            ref={partOf(key)}
            onChange={(next) => put(replaceCondition(conditions, condition, next))}
            onRemove={() => remove(index)}
          />
        );
      })}
      {first && (
        <HStack gap={2} wrap="wrap">
          <Button ref={addButton} label={t('requestCatalog.rule.add')} size="sm" onClick={() => put([...conditions, ruleFor(first, 'answered')])} />
          {/* A group inside a group needs room for its own rules below it. */}
          {conditions.length > 0 && depth + 1 < MAX_DEPTH && (
            <Button
              label={t('requestCatalog.rule.addGroup')}
              size="sm"
              variant="ghost"
              onClick={() => put([...conditions, { type: type === 'all' ? 'any' : 'all', conditions: [ruleFor(first, 'answered'), ruleFor(first, 'answered')] }])}
            />
          )}
        </HStack>
      )}
    </VStack>
  );
}

interface Props extends Known {
  label: string;
  /** What holds without any condition. */
  none: string;
  condition: Condition | null | undefined;
  onChange: (condition: Condition | null) => void;
}

/** When a field is shown or required. The conditions ask only for answers that are given before the field. */
export function ConditionEditor({ label, none, condition, fields, definition, onChange }: Props) {
  const { t } = useTranslation();
  return (
    <VStack gap={2} role="group" aria-label={label}>
      <Text type="label">{label}</Text>
      {!condition && <Text type="supporting" color="secondary">{fields.length > 0 ? none : `${none} ${t('requestCatalog.rule.noFields')}`}</Text>}
      <GroupEditor group={groupOf(condition)} known={{ fields, definition }} depth={1} onChange={(group) => onChange(conditionOf(group))} />
    </VStack>
  );
}

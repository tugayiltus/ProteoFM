import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useRef, type Ref, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';
import { EditorNumberInput } from '../../shell/EditorNumberInput';
import { oneOf } from '../assets/assets';
import { conditionOf, groupOf, isGroup, keyOf, replaceCondition, ruleFor, testOf, testsFor, TESTS, type Group, type GroupMode, type Rule } from './conditions';
import { allFields, isOfType, MAX_DEPTH, type Condition, type Definition, type Field } from './definition';
import { useFocusAfterRemoval } from './useFocusAfterRemoval';

const MODES = ['all', 'any'] as const satisfies readonly GroupMode[];

interface Known {
  /** The fields that a new rule can ask for. */
  fields: Field[];
  all: Definition;
}

/** One question about one earlier answer. */
interface RuleProps {
  rule: Rule;
  /** The place among the conditions beside it, from 1. */
  number: number;
  known: Known;
  ref: Ref<HTMLElement>;
  onChange: (rule: Rule) => void;
  onRemove: () => void;
}

function RuleEditor({ rule, number, known: { fields, all }, ref, onChange, onRemove }: RuleProps) {
  const { t } = useTranslation();
  const asked = allFields(all).find(({ id }) => id === rule.fieldId);
  // A field that no longer fits stays in sight, so that the fault can be understood and put right.
  const offered = asked && !fields.includes(asked) ? [...fields, asked] : fields;
  const test = testOf(rule);
  const tests = asked ? testsFor(asked) : [];
  return (
    <VStack gap={2} ref={ref} tabIndex={-1} role="group" aria-label={t('procedures.rule.name', { number })}>
      <HStack gap={2} wrap="wrap" vAlign="end">
        <Selector
          label={t('procedures.rule.field')}
          {...(asked && { value: asked.id })}
          placeholder={t('procedures.rule.lostField')}
          options={offered.map(({ id, label }) => ({ value: id, label: label.trim() || t('procedures.unnamedField') }))}
          onChange={(id) => {
            const field = offered.find((one) => one.id === id);
            if (field) {
              onChange(ruleFor(field, testsFor(field).includes(test) ? test : 'answered'));
            }
          }}
        />
        <Selector
          label={t('procedures.rule.test')}
          value={test}
          options={(tests.includes(test) ? tests : [...tests, test]).map((value) => ({ value, label: t(`procedures.test.${value}`) }))}
          onChange={(value) => {
            const next = oneOf(TESTS, value);
            if (asked && next) {
              onChange(ruleFor(asked, next, rule.type === 'number' ? rule.value : 0));
            }
          }}
        />
        {rule.type === 'option' && asked && isOfType(asked, 'singleChoice', 'multipleChoice') && (
          <Selector
            label={t('procedures.rule.option')}
            {...(asked.options.some(({ id }) => id === rule.optionId) && { value: rule.optionId })}
            placeholder={t('procedures.rule.lostOption')}
            options={asked.options.map(({ id, label }, index) => ({ value: id, label: label.trim() || t('procedures.option', { number: index + 1 }) }))}
            onChange={(optionId) => onChange({ ...rule, optionId })}
          />
        )}
        {rule.type === 'number' && (
          <EditorNumberInput label={t('procedures.rule.value')} value={rule.value} onChange={(value) => onChange({ ...rule, value })} />
        )}
        <Button label={t('procedures.rule.remove')} variant="ghost" onClick={onRemove}>{t('common.remove')}</Button>
      </HStack>
    </VStack>
  );
}

interface GroupProps {
  group: Group;
  known: Known;
  /** Takes the focus when the last condition is gone and none can be added. */
  home: RefObject<HTMLElement | null>;
  depth: number;
  onChange: (group: Group) => void;
}

function GroupEditor({ group, known, home, depth, onChange }: GroupProps) {
  const { t } = useTranslation();
  const { conditions } = group;
  const [first] = known.fields;
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval(home);
  const put = (old: Condition, next: Condition) => onChange({ ...group, conditions: replaceCondition(conditions, old, next) });
  const remove = (index: number) => {
    onChange({ ...group, conditions: conditions.filter((_, at) => at !== index) });
    onRemoved(conditions.map(keyOf), index);
  };
  return (
    <VStack gap={3}>
      {conditions.length > 1 && (
        <Selector
          label={t('procedures.rule.mode')}
          value={group.type}
          options={MODES.map((value) => ({ value, label: t(`procedures.rule.${value}`) }))}
          onChange={(value) => onChange({ ...group, type: oneOf(MODES, value) ?? group.type })}
        />
      )}
      {conditions.map((condition, index) => (isGroup(condition)
        ? (
          <Card key={keyOf(condition)} variant="muted">
            <VStack ref={partOf(keyOf(condition))} tabIndex={-1} role="group" aria-label={t('procedures.rule.groupName', { number: index + 1 })}>
              <GroupEditor
                group={groupOf(condition)}
                known={known}
                home={home}
                depth={depth + 1}
                onChange={(next) => (next.conditions.length > 0 ? put(condition, next) : remove(index))}
              />
            </VStack>
          </Card>
        )
        : (
          <RuleEditor
            key={keyOf(condition)}
            rule={condition}
            number={index + 1}
            known={known}
            ref={partOf(keyOf(condition))}
            onChange={(next) => put(condition, next)}
            onRemove={() => remove(index)}
          />
        )))}
      {first && (
        <HStack gap={2} wrap="wrap">
          <Button
            ref={addButton}
            label={t('procedures.rule.add')}
            size="sm"
            onClick={() => onChange({ ...group, conditions: [...conditions, ruleFor(first, 'answered')] })}
          />
          {/* A group inside a group needs room for its own rules below it. */}
          {conditions.length > 0 && depth + 1 < MAX_DEPTH && (
            <Button
              label={t('procedures.rule.addGroup')}
              size="sm"
              variant="ghost"
              onClick={() => onChange({
                ...group,
                conditions: [...conditions, { type: group.type === 'all' ? 'any' : 'all', conditions: [ruleFor(first, 'answered'), ruleFor(first, 'answered')] }],
              })}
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
  condition: Condition | null;
  onChange: (condition: Condition | null) => void;
}

/** When a field is shown or required. The conditions ask only for answers that are given before the field. */
export function ConditionEditor({ label, none, condition, fields, all, onChange }: Props) {
  const { t } = useTranslation();
  const home = useRef<HTMLElement>(null);
  return (
    <VStack gap={2} ref={home} tabIndex={-1} role="group" aria-label={label}>
      <Text type="label">{label}</Text>
      {!condition && <Text type="supporting" color="secondary">{fields.length > 0 ? none : `${none} ${t('procedures.rule.noFields')}`}</Text>}
      <GroupEditor group={groupOf(condition)} known={{ fields, all }} home={home} depth={1} onChange={(group) => onChange(conditionOf(group))} />
    </VStack>
  );
}

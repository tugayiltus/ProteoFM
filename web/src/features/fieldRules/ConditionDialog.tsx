import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { oneOf } from '../assets/assets';
import { fullName, useAllDepartments } from '../departments/departments';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { useMemberName } from '../members/members';
import { limited } from '../procedures/textLimits';
import { useAllTeams } from '../teams/teams';
import {
  KINDS_AT, LARGEST_RADIUS, LEAST_RADIUS, LONGEST_KEEP_DAYS, LONGEST_NOTE, LONGEST_SUBJECT, newCondition, QUANTITIES, TARGETS, UNITS_OF,
  type FieldCondition, type FieldStage,
} from './fieldRules';
import { useNumberEntries, type NumberEntries } from './useNumberEntries';

interface PartProps { condition: FieldCondition; onChange: (condition: FieldCondition) => void }
interface NumberProps extends PartProps { watch: NumberEntries['watch'] }

function GroupFields({ condition, onChange }: PartProps) {
  const { t } = useTranslation();
  const teams = useAllTeams(true);
  const departments = useAllDepartments();
  const teamIds = condition.teamIds ?? [];
  const departmentIds = condition.departmentIds ?? [];
  // An inactive one stays in the list while the condition names it, so that it can be taken out.
  const teamOptions = (teams.data ?? []).filter(({ id, isActive }) => isActive || teamIds.includes(id));
  const departmentOptions = (departments.data ?? []).filter(({ id, isActive }) => isActive || departmentIds.includes(id));
  const shared = { hasSearch: true, searchPlaceholder: t('fieldRules.find'), emptySearchText: t('fieldRules.nothingFound'), placeholder: t('common.choose') };
  return (
    <>
      <ProblemBanner error={teams.error ?? departments.error} />
      <Text type="supporting" color="secondary">{t('fieldRules.groupsHelp')}</Text>
      <MultiSelector
        {...shared}
        label={t('fieldRules.field.teamIds')}
        emptyText={t('teams.none')}
        isLoading={teams.isPending}
        triggerDisplay="labels"
        options={teamOptions.map(({ id, name }) => ({ value: id, label: name }))}
        value={teamIds}
        onChange={(value) => onChange({ ...condition, teamIds: value })}
      />
      <MultiSelector
        {...shared}
        label={t('fieldRules.field.departmentIds')}
        emptyText={t('departments.none')}
        isLoading={departments.isPending}
        triggerDisplay="labels"
        options={departmentOptions.map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
        value={departmentIds}
        onChange={(value) => onChange({ ...condition, departmentIds: value })}
      />
    </>
  );
}

function PersonFields({ condition, onChange }: PartProps) {
  const { t } = useTranslation();
  const id = condition.memberId ?? null;
  /** The person as it was chosen here. The condition holds only the id. */
  const [chosen, setChosen] = useState<PersonItem | null>(null);
  const name = useMemberName(chosen?.id === id ? null : id);
  const person = chosen?.id === id ? chosen : id && { id, name: name ?? t('procedures.contents.unknownPerson'), isActive: true };
  return (
    <PeoplePicker
      label={t('fieldRules.field.memberId')}
      chosen={person ? [person] : []}
      onChange={([next]) => {
        setChosen(next ?? null);
        onChange({ ...condition, memberId: next?.id ?? null });
      }}
      isSingle
    />
  );
}

function PlaceFields({ condition, onChange, watch }: NumberProps) {
  const { t } = useTranslation();
  return (
    <>
      <Selector
        label={t('fieldRules.field.target')}
        description={t('fieldRules.targetHelp')}
        value={condition.target ?? ''}
        options={TARGETS.map((target) => ({ value: target, label: t(`fieldRules.target.${target}`) }))}
        onChange={(value) => onChange({ ...condition, target: oneOf(TARGETS, value) })}
        isRequired
      />
      <NumberInput
        label={t('fieldRules.field.radiusMeters')}
        description={t('fieldRules.radiusHelp')}
        value={condition.radiusMeters}
        min={LEAST_RADIUS}
        max={LARGEST_RADIUS}
        units="m"
        isIntegerOnly
        isRequired
        onChange={(radiusMeters) => onChange({ ...condition, radiusMeters })}
        onEntryErrorChange={watch('radiusMeters')}
      />
      <NumberInput
        label={t('fieldRules.field.keepDays')}
        description={t('fieldRules.keepHelp')}
        value={condition.keepDays}
        min={1}
        max={LONGEST_KEEP_DAYS}
        isIntegerOnly
        isRequired
        onChange={(keepDays) => onChange({ ...condition, keepDays })}
        onEntryErrorChange={watch('keepDays')}
      />
    </>
  );
}

function MeasurementFields({ condition, onChange, watch }: NumberProps) {
  const { t } = useTranslation();
  const quantity = condition.quantity ?? QUANTITIES[0];
  return (
    <>
      <TextInput
        label={t('fieldRules.measuredThing')}
        {...limited({ value: condition.subject ?? '', onChange: (subject) => onChange({ ...condition, subject: subject || null }) }, LONGEST_SUBJECT)}
        isOptional
      />
      <HStack gap={3} wrap="wrap">
        <Selector
          label={t('fieldRules.field.quantity')}
          value={quantity}
          options={QUANTITIES.map((one) => ({ value: one, label: t(`fieldRules.quantity.${one}`) }))}
          onChange={(value) => {
            const next = oneOf(QUANTITIES, value) ?? quantity;
            // The limits were numbers of the other quantity.
            onChange({ ...condition, quantity: next, unit: UNITS_OF[next][0], least: null, most: null });
          }}
          isRequired
        />
        <Selector
          label={t('fieldRules.field.unit')}
          value={condition.unit ?? ''}
          options={UNITS_OF[quantity].map((unit) => ({ value: unit, label: t(`fieldRules.unit.${unit}`) }))}
          onChange={(value) => onChange({ ...condition, unit: oneOf(UNITS_OF[quantity], value) })}
          isRequired
        />
      </HStack>
      <Text type="supporting" color="secondary">{t('fieldRules.limitsHelp')}</Text>
      <HStack gap={3} wrap="wrap">
        <NumberInput
          label={t('fieldRules.field.least')} value={condition.least} step={null} hasClear
          onChange={(least) => onChange({ ...condition, least })}
          onEntryErrorChange={watch('least')}
        />
        <NumberInput
          label={t('fieldRules.field.most')} value={condition.most} step={null} hasClear
          onChange={(most) => onChange({ ...condition, most })}
          onEntryErrorChange={watch('most')}
        />
      </HStack>
    </>
  );
}

function Fields({ watch, ...props }: NumberProps) {
  const { t } = useTranslation();
  const { condition, onChange } = props;
  switch (condition.kind) {
    case 'AllowedGroups':
      return <GroupFields {...props} />;
    case 'AuthorizedPerson':
      return <PersonFields {...props} />;
    case 'Place':
      return <PlaceFields {...props} watch={watch} />;
    case 'DocumentRead':
    case 'VideoWatched':
      return (
        <TextInput
          label={t(`fieldRules.subjectOf.${condition.kind}`)}
          description={t('fieldRules.subjectHelp')}
          {...limited({ value: condition.subject ?? '', onChange: (subject) => onChange({ ...condition, subject: subject || null }) }, LONGEST_SUBJECT)}
          isRequired
        />
      );
    case 'FinalMeasurement':
      return <MeasurementFields {...props} watch={watch} />;
    case 'SolutionNote':
      return (
        <NumberInput
          label={t('fieldRules.field.leastCharacters')}
          value={condition.leastCharacters}
          min={1}
          max={LONGEST_NOTE}
          isIntegerOnly
          isRequired
          onChange={(leastCharacters) => onChange({ ...condition, leastCharacters })}
          onEntryErrorChange={watch('leastCharacters')}
        />
      );
    default:
      return <Text type="supporting" color="secondary">{t(`fieldRules.help.${condition.kind}`)}</Text>;
  }
}

interface Props {
  stage: FieldStage;
  /** Null for a new condition. Its kind can be chosen, and stays afterwards. */
  condition: FieldCondition | null;
  onSave: (condition: FieldCondition) => Promise<unknown>;
  onReload: () => void;
  onClose: () => void;
}

/** One condition of a stage. The draft may be incomplete: the page then tells what is missing. */
export function ConditionDialog({ stage, condition: saved, onSave, onReload, onClose }: Props) {
  const { t } = useTranslation();
  const [condition, setCondition] = useState(saved);
  const { watch, requireReadable } = useNumberEntries();
  const save = useMutation({
    mutationFn: async (next: FieldCondition) => {
      requireReadable();
      await onSave(next);
    },
    onSuccess: onClose,
  });
  const kinds = KINDS_AT[stage];
  return (
    <EditDialog
      title={saved ? t(`fieldRules.kind.${saved.kind}`) : t('fieldRules.add')}
      subtitle={t(`fieldRules.stage.${stage}`)}
      error={save.error}
      isUnsaved={!save.isPending && JSON.stringify(condition) !== JSON.stringify(saved)}
      isSaving={save.isPending}
      {...(condition && { onSave: () => save.mutate(condition) })}
      onReload={onReload}
      onClose={onClose}
    >
      <Unconfirmed error={save.error} />
      {!saved && (
        <Selector
          label={t('fieldRules.condition')}
          value={condition?.kind ?? ''}
          placeholder={t('common.choose')}
          options={kinds.map((kind) => ({ value: kind, label: t(`fieldRules.kind.${kind}`) }))}
          onChange={(value) => {
            const kind = oneOf(kinds, value);
            setCondition(kind && newCondition(stage, kind));
          }}
          isRequired
        />
      )}
      {condition && <Fields condition={condition} onChange={setCondition} watch={watch} />}
    </EditDialog>
  );
}

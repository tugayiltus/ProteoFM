import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, type Entry } from '../assets/assets';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { NumberField, TeamPicker } from './MeterInputs';
import { conditionsOf, useMeterChanges, type MeterDetails, type MeterRule } from './meters';
import { useMeterFields } from './useMeterFields';

/** When a meter makes work, and which work. The condition of a rule never changes, because its past work belongs to it. */
export function RuleDialog({ meter: { meter }, edited, onClose }: { meter: MeterDetails; edited?: MeterRule; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const fields = useMeterFields();
  const { addRule, changeRule, refresh } = useMeterChanges(meter.id);
  const [type, setType] = useState<Entry | null>(edited ? { id: edited.workType.id, label: typeName(t, edited.workType) } : null);
  const [category, setCategory] = useState<Entry | null>(edited?.category ? { id: edited.category.id, label: edited.category.name } : null);
  const [team, setTeam] = useState<Entry | null>(edited ? { id: edited.team.id, label: edited.team.name } : null);
  const [isActive, setIsActive] = useState(edited?.isActive ?? true);
  const conditions = conditionsOf(meter.kind);
  const form = useForm({
    initial: {
      condition: edited?.condition ?? conditions[0] ?? 'Above',
      threshold: edited?.threshold.toString() ?? '',
      startValue: edited ? '' : (meter.present?.value.toString() ?? '0'),
      title: edited?.title ?? '',
      description: edited?.description ?? '',
      workTypeId: edited?.workType.id ?? '',
      categoryId: edited?.category?.id ?? '',
      priority: edited?.priority ?? 'Medium',
      teamId: edited?.team.id ?? '',
    },
    required: ({ condition }) => [
      'condition', 'threshold', 'title', 'workTypeId', 'priority', 'teamId',
      ...(condition === 'EveryUse' && !edited ? ['startValue' as const] : []),
    ],
    submit: async (values) => {
      const isByUse = values.condition === 'EveryUse';
      fields.check(['threshold', ...(isByUse ? ['startValue'] : [])]);
      const terms = {
        threshold: Number(values.threshold),
        startValue: isByUse && values.startValue !== '' ? Number(values.startValue) : null,
        title: values.title.trim(),
        description: values.description.trim(),
        workTypeId: values.workTypeId,
        categoryId: values.categoryId || null,
        priority: oneOf(PRIORITIES, values.priority) ?? 'Medium',
        teamId: values.teamId,
      };
      await (edited
        ? changeRule(edited.id, { version: edited.version, isActive, terms })
        : addRule({ condition: oneOf(conditions, values.condition) ?? 'Above', terms }));
      onClose();
    },
  });
  const isByUse = form.values.condition === 'EveryUse';
  return (
    <EditDialog
      title={t(edited ? 'meters.editRule' : 'meters.addRule')}
      subtitle={meter.name}
      error={form.error}
      isUnsaved={form.isUnsaved || isActive !== (edited?.isActive ?? true)}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!edited && (
            <Selector
              {...form.field('condition')}
              label={t('meters.when')}
              options={conditions.map((value) => ({ value, label: t(`meters.condition.${value}`) }))}
            />
          )}
          <NumberField
            name="threshold"
            label={t(isByUse ? 'meters.every' : 'meters.limit')}
            units={meter.unit}
            field={form.field('threshold')}
            fields={fields}
          />
          {isByUse && (
            <NumberField
              name="startValue"
              label={t('meters.countFrom')}
              description={t(edited ? 'meters.countFromStays' : 'meters.countFromHelp')}
              units={meter.unit}
              field={form.field('startValue')}
              fields={fields}
            />
          )}
          <TextInput {...form.field('title')} label={t('requests.subject')} />
          <TextArea {...form.field('description')} label={t('requests.description')} />
          <WorkTypePicker
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
          />
          <RequestCategoryPicker
            value={category}
            onChange={(next) => {
              setCategory(next);
              form.set('categoryId', next?.id ?? '');
            }}
            status={form.field('categoryId').status}
            isRequired={false}
          />
          <Selector
            {...form.field('priority')}
            label={t('requestCategories.priority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
          />
          <TeamPicker
            site={meter.facilityId}
            value={team}
            onChange={(next) => {
              setTeam(next);
              form.set('teamId', next?.id ?? '');
            }}
            status={form.field('teamId').status}
          />
          {edited && <CheckboxInput label={t('meters.ruleInUse')} value={isActive} onChange={setIsActive} />}
        </VStack>
      </form>
    </EditDialog>
  );
}

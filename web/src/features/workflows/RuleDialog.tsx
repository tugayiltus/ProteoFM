import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useLocationTree } from '../locations/locations';
import { TargetChoice } from '../sla/TargetChoice';
import { RECIPIENTS } from '../sla/escalations';
import { useRecipientName } from '../sla/useRecipientName';
import { PRIORITIES, typeName, useAllRequestCategories, useAllWorkTypes } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import { WORK_STATUSES } from '../workOrders/workOrders';
import { NO, readRule, RECIPIENT_FIELD, ruleValues, serverNames, TARGET_FIELDS, YES } from './ruleForm';
import { ACTIONS, TRIGGERS, useRuleChanges, type AutomationRule } from './workflows';

const INVALID = 400;
const LEAST_DAYS = 0;

interface Props {
  /** The rule whose draft changes, or null for a new one. */
  source: AutomationRule | null;
  onClose: () => void;
  onSaved?: (rule: AutomationRule) => void;
}

/** Writes the draft of a rule: when, for which work, and the one thing that then happens. */
export function RuleDialog({ source, onClose, onSaved }: Props) {
  const { t } = useTranslation();
  const changes = useRuleChanges();
  const recipientName = useRecipientName();
  const statusName = useStatusName();
  const { data: locations, error: locationsError } = useLocationTree();
  const { data: types, error: typesError } = useAllWorkTypes(true);
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const formId = useId();
  // What the person saw stays the base, also when the rule behind it is read again.
  const [start] = useState(source);
  /** A text that is no number stays with its field, so the number before it must not be saved. */
  const areDaysUnread = useRef(false);
  const form = useForm<string>({
    initial: ruleValues(start?.name ?? '', start?.definition ?? null),
    required: ({ action }) => ['name', 'trigger', 'action', ...(action === 'FollowUp' ? ['title', 'description', 'newWorkTypeId'] : [])],
    serverNames,
    submit: async (values) => {
      const { definition, wrong: unfit } = readRule(values);
      const wrong = { ...unfit, ...(values.action === 'FollowUp' && areDaysUnread.current && { [serverNames.days]: ['number'] }) };
      if (Object.keys(wrong).length > 0) {
        throw new ApiError(INVALID, 'validation.failed', wrong);
      }

      const name = (values.name ?? '').trim();
      const saved = await (start ? changes.change(start, name, definition) : changes.add(name, definition));
      await changes.refresh();
      onClose();
      onSaved?.(saved);
    },
  });
  const { trigger, action, facilityId } = form.values;
  const { value: days, ...daysField } = form.field('days');
  const optional = (name: string) => ({
    ...form.field(name),
    value: form.values[name] || null,
    placeholder: t('workflows.rules.any'),
    onChange: (value: string | null) => form.set(name, value ?? ''),
    hasClear: true as const,
  });
  /** What went out of use is offered only where the rule names it already. */
  const inUse = <T extends { id: string; isActive: boolean }>(items: readonly T[] | undefined, chosen: string | undefined) => (
    (items ?? []).filter(({ id, isActive }) => isActive || id === chosen)
  );
  const typeOptions = (chosen: string | undefined) => inUse(types, chosen).map((type) => ({ value: type.id, label: typeName(t, type) }));
  const isRecipientMissing = form.error instanceof ApiError && RECIPIENT_FIELD in form.error.fields
    && !RECIPIENTS.some((recipient) => form.values[recipient] === YES);
  return (
    <EditDialog
      title={start ? t('workflows.rules.editTitle', { name: start.name }) : t('workflows.rules.add')}
      {...(start && { subtitle: t('workflows.rules.editHelp') })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void changes.refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={6}>
          <ProblemBanner error={locationsError ?? typesError ?? categoriesError} />
          <TextInput {...form.field('name')} label={t('workflows.rules.name')} />
          <Selector
            {...form.field('trigger')}
            label={t('workflows.rules.trigger')}
            options={TRIGGERS.map((value) => ({ value, label: t(`workflows.rules.triggers.${value}`) }))}
          />
          <VStack gap={3} role="group" aria-label={t('workflows.rules.condition')}>
            <Text weight="semibold">{t('workflows.rules.condition')}</Text>
            <Text type="supporting" color="secondary">{t('workflows.rules.conditionHelp')}</Text>
            {trigger === 'StatusChanged' && (
              <Selector
                {...optional('status')}
                label={t('workflows.rules.newStatus')}
                options={WORK_STATUSES.map((value) => ({ value, label: statusName(value) }))}
              />
            )}
            <Selector
              {...optional('facilityId')}
              label={t('members.site')}
              onChange={(value: string | null) => {
                form.set('facilityId', value ?? '');
                // A team or a person of another site cannot get the work of this one.
                form.set(TARGET_FIELDS.team, '');
                form.set(TARGET_FIELDS.person, '');
              }}
              options={inUse(locations?.filter(({ kind }) => kind === 'Facility'), facilityId).map((item) => namedOption(t, item))}
              hasSearch
            />
            <Selector {...optional('workTypeId')} label={t('approvals.workType')} options={typeOptions(form.values.workTypeId)} hasSearch />
            <Selector
              {...optional('categoryId')}
              label={t('requests.category')}
              options={inUse(categories, form.values.categoryId).map(({ id, name }) => ({ value: id, label: name }))}
              hasSearch
            />
            <Selector
              {...optional('priority')}
              label={t('requestCategories.priority')}
              options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
            />
            <Selector
              {...optional('origin')}
              label={t('workflows.rules.origin')}
              options={[{ value: YES, label: t('workflows.rules.request') }, { value: NO, label: t('workflows.rules.notRequest') }]}
            />
          </VStack>
          <Selector
            {...form.field('action')}
            label={t('workflows.rules.action')}
            options={ACTIONS.map((value) => ({ value, label: t(`workflows.rules.actions.${value}`) }))}
          />
          {action === 'Notify' && (
            <VStack gap={2} role="group" aria-label={t('workflows.rules.recipients')} {...(isRecipientMissing && { 'data-invalid': '' })}>
              <Text weight="semibold">{t('workflows.rules.recipients')}</Text>
              {isRecipientMissing && <Banner role="alert" status="error" container="card" title={t('workflows.rules.recipientMissing')} />}
              {RECIPIENTS.map((recipient) => (
                <CheckboxInput
                  key={recipient}
                  label={recipientName(recipient)}
                  value={form.values[recipient] === YES}
                  onChange={(value) => form.set(recipient, value ? YES : '')}
                />
              ))}
            </VStack>
          )}
          {action === 'FollowUp' && (
            <>
              <TextInput {...form.field('title')} label={t('workflows.rules.followUp.title')} />
              <TextArea
                {...form.field('description')}
                label={t('workflows.rules.followUp.description')}
                description={t('workflows.rules.followUp.descriptionHelp')}
              />
              <Selector {...form.field('newWorkTypeId')} label={t('approvals.workType')} options={typeOptions(form.values.newWorkTypeId)} hasSearch />
              <Selector
                {...form.field('newPriority')}
                label={t('workflows.rules.followUp.priority')}
                options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
              />
              <NumberInput
                {...daysField}
                label={t('workflows.rules.followUp.days')}
                units={t('workflows.rules.followUp.daysUnit')}
                value={days === '' ? null : Number(days)}
                onChange={(value) => form.set('days', value?.toString() ?? '')}
                onEntryErrorChange={(error) => {
                  areDaysUnread.current = error !== null;
                }}
                min={LEAST_DAYS}
                isIntegerOnly
                hasClear
              />
            </>
          )}
          {action !== 'Notify' && (
            <TargetChoice
              fields={TARGET_FIELDS}
              labels={{
                kind: t('workflows.rules.targetKind'),
                nobody: t('workflows.rules.nobody'),
                team: t('workflows.rules.team'),
                person: t('workflows.rules.person'),
              }}
              form={form}
              facilityId={facilityId || null}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}

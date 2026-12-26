import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { DateFields } from './DateFields';
import { dayOfPeriod, timeAt, usePlan, type Period } from './maintenance';
import { useDateEntries } from './useDateEntries';
import { usePlanChanges } from './usePlanChanges';

/** Gives one period another time. The periods after it stay where they are, and the first target stays in the record. */
export function MoveDialog({ period, onClose }: { period: Period; onClose: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const formId = useId();
  const [{ planId, periodOn, title, asset, dueAt, firstDueAt, timeZone }] = useState(period);
  const { data: plan, error, refetch } = usePlan(planId);
  const { move, refresh } = usePlanChanges(planId);
  const entries = useDateEntries();
  const form = useForm({
    initial: { day: dayOfPeriod({ dueAt, timeZone }), localMinute: timeAt(dueAt, timeZone), reason: '' },
    required: ['day', 'localMinute', 'reason'],
    serverNames: { day: 'dueOn' },
    submit: async ({ day, localMinute, reason }) => {
      const minute = entries.minuteFrom(localMinute);
      if (!plan) {
        // Without the plan there is no version to change. The dialog has no form before it is read.
        throw new Error('The plan is not read yet');
      }

      await move(periodOn, { version: plan.version, dueOn: day, localMinute: minute, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('maintenance.move')}
      subtitle={`${title} · ${asset.name}`}
      error={form.error ?? error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending || (!plan && !error)}
      form={formId}
      onReload={() => void Promise.all([refresh(), refetch()])}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('maintenance.firstTarget', { time: dateTimeIn(timeZone, firstDueAt) })}</Text>
      {!plan && !error && <Spinner label={t('common.loading')} />}
      {plan && (
        <form id={formId} {...form.formProps}>
          <VStack gap={4}>
            <DateFields
              field={form.field}
              dayLabel={t('maintenance.newDay')}
              timeZone={timeZone}
              reasonHelp={t('maintenance.moveHelp')}
              watch={entries.watch}
            />
          </VStack>
        </form>
      )}
    </EditDialog>
  );
}

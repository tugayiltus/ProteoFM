import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { DateFields } from './DateFields';
import { dayOfPeriod, planAddress, timeAt, usePeriodToMove, type Period } from './maintenance';
import { useDateEntries } from './useDateEntries';
import { usePlanChanges } from './usePlanChanges';

type Start = NonNullable<ReturnType<typeof usePeriodToMove>['data']>;

function MoveForm({ start, onClose }: { start: Start; onClose: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const formId = useId();
  // Period and version stay those of one moment, also when they are read again behind the dialog.
  const [{ version, state, period: { planId, periodOn, title, asset, dueAt, firstDueAt, timeZone } }] = useState(start);
  const { move, refresh } = usePlanChanges(planId);
  const entries = useDateEntries();
  const form = useForm({
    initial: { day: dayOfPeriod({ dueAt, timeZone }), localMinute: timeAt(dueAt, timeZone), reason: '' },
    required: ['day', 'localMinute', 'reason'],
    serverNames: { day: 'dueOn' },
    submit: async ({ day, localMinute, reason }) => {
      const minute = entries.minuteFrom(localMinute);
      await move(periodOn, { version, dueOn: day, localMinute: minute, reason: reason.trim() });
      onClose();
    },
  });
  const isSuspended = state === 'Suspended';
  return (
    <EditDialog
      title={t('maintenance.move')}
      subtitle={`${title} · ${sampleName(t, asset)}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={isSuspended ? undefined : formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('maintenance.firstTarget', { time: dateTimeIn(timeZone, firstDueAt) })}</Text>
      {isSuspended ? (
        <>
          <Text>{t('maintenance.goOnFirst')}</Text>
          <Link href={planAddress(planId)}>{t('maintenance.back')}</Link>
        </>
      ) : (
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

/** Gives one period another time. The periods after it stay where they are, and the first target stays in the record. */
export function MoveDialog({ period, onClose }: { period: Pick<Period, 'planId' | 'periodOn'>; onClose: () => void }) {
  const { t } = useTranslation();
  const { data, error, refetch } = usePeriodToMove(period);
  if (data) {
    return <MoveForm start={data} onClose={onClose} />;
  }

  return error
    ? (
      <EditDialog title={t('maintenance.move')} error={error} isUnsaved={false} isSaving={false} onReload={() => void refetch()} onClose={onClose}>
        {null}
      </EditDialog>
    )
    : <Spinner label={t('common.loading')} />;
}

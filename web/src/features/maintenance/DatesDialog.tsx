import { VStack } from '@astryxdesign/core/Stack';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { timeOf } from '../workOrders/repetition';
import { DateFields } from './DateFields';
import type { PlanRevision } from './maintenance';
import { useDateEntries } from './useDateEntries';
import { usePlanChanges } from './usePlanChanges';

interface Props { id: string; version: number; revision: PlanRevision; onClose: () => void }

/** Gives a plan another first day, because another plan needs the same asset or the same people. The plan waits as a draft again. */
export function DatesDialog({ id, version, revision: { terms }, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const { change, refresh } = usePlanChanges(id);
  const entries = useDateEntries();
  const form = useForm({
    initial: { day: terms.startsOn, localMinute: timeOf(terms.localMinute), reason: '' },
    required: ['day', 'localMinute', 'reason'],
    serverNames: { day: 'startsOn' },
    submit: async ({ day, localMinute, reason }) => {
      const minute = entries.minuteFrom(localMinute);
      await change({ version, reason: reason.trim(), terms: { ...terms, startsOn: day, localMinute: minute } });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('maintenance.otherDate')}
      subtitle={terms.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <DateFields
            field={form.field}
            dayLabel={t('maintenance.startsOn')}
            timeZone={terms.timeZone}
            reasonHelp={t('maintenance.otherDateHelp')}
            watch={entries.watch}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}

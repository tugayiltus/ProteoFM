import { VStack } from '@astryxdesign/core/Stack';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { timeOf } from '../workOrders/repetition';
import { DateFields } from './DateFields';
import { PlanProblems } from './labels';
import type { PlanRevision } from './maintenance';
import { useDateEntries } from './useDateEntries';
import { usePlanChanges } from './usePlanChanges';

/** The fields of the server that this dialog has. */
const SHOWN = ['startsOn', 'localMinute', 'reason'];

interface Props { id: string; version: number; revision: PlanRevision; onClose: () => void }

/** Gives a plan another first day, because another plan needs the same asset or the same people. The plan waits as a draft again. */
export function DatesDialog({ id, version, revision, onClose }: Props) {
  const { t } = useTranslation();
  // The plan can be read again behind the dialog. The version must stay the one of the terms that are sent.
  const [start] = useState({ version, terms: revision.terms });
  const { terms } = start;
  const formId = useId();
  const { change, refresh } = usePlanChanges(id);
  const entries = useDateEntries();
  const form = useForm({
    initial: { day: terms.startsOn, localMinute: timeOf(terms.localMinute), reason: '' },
    required: ['day', 'localMinute', 'reason'],
    serverNames: { day: 'startsOn' },
    submit: async ({ day, localMinute, reason }) => {
      const minute = entries.minuteFrom(localMinute);
      await change({ version: start.version, reason: reason.trim(), terms: { ...terms, startsOn: day, localMinute: minute } });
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
      <PlanProblems error={form.error} shown={SHOWN} />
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

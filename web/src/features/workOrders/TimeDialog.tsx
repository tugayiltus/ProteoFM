import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime, instantOf, isClockTime } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

const BAD_REQUEST = 400;
const ENDS = ['startedAt', 'endedAt'] as const;

/** Records time that no timer has measured. Both ends start with now, so that on the same day only the clock times change. */
export function TimeDialog({ workOrder: { id, title, timeZone }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const [now] = useState(() => clockTime(Date.now(), timeZone));
  // An input keeps a text that is no time to itself, so the form would send the time before it.
  const wrongEntries = useRef({ startedAt: false, endedAt: false });
  const form = useForm({
    initial: { startedAt: now, endedAt: now, note: '' },
    required: ENDS,
    submit: async ({ startedAt, endedAt, note }) => {
      const wrong = ENDS.filter((name) => wrongEntries.current[name]);
      if (wrong.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(wrong.map((name) => [name, ['invalid']])));
      }

      const body = { startedAt: instantOf(startedAt, timeZone), endedAt: instantOf(endedAt, timeZone), note: note.trim() || null };
      await sendOnce([orgId, id, 'time', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/time-entries', { params: { path: { orgId, id } }, body, headers }))
      ));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('fieldWork.addTime')}
      subtitle={title}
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
          {ENDS.map((name) => {
            const { value, htmlName: _name, onChange, isRequired, ...status } = form.field(name);
            return (
              <DateTimeInput
                key={name}
                label={t(`fieldWork.${name}`)}
                description={t('workOrders.dueHelp', { zone: timeZone })}
                value={isClockTime(value) ? value : undefined}
                onChange={(next) => onChange(next ?? '')}
                onEntryErrorChange={(error) => {
                  wrongEntries.current[name] = error !== null;
                }}
                isRequired={isRequired}
                {...status}
              />
            );
          })}
          <TextArea {...form.field('note')} label={t('fieldWork.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}

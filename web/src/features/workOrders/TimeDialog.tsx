import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { clockTime, latestClearTime, onlyInstantOf } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { ACTIVITIES, isSettled, useSendWork, useUnconfirmedTime } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

const BAD_REQUEST = 400;
const ENDS = ['startedAt', 'endedAt'] as const;

const refused = (names: readonly (typeof ENDS)[number][], code: string) => (
  new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(names.map((name) => [name, [code]])))
);

/**
 * Records time that no timer has measured. Both ends start with now, so that on the same day only the clock times change.
 * Recorded time cannot be deleted. While the answer to an entry is missing, only this entry can be sent, as it was.
 */
export function TimeDialog({ workOrder: { id, title, timeZone }, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  const [sent, keepSent] = useUnconfirmedTime(id);
  const [now] = useState(() => clockTime(latestClearTime(Date.now(), timeZone), timeZone));
  // An input keeps a text that is no time to itself, so the form would send the time before it.
  const wrongEntries = useRef({ startedAt: false, endedAt: false });
  const form = useForm({
    initial: sent?.values ?? { activity: ACTIVITIES[0], startedAt: now, endedAt: now, note: '' },
    required: ENDS,
    submit: async (values) => {
      const wrong = ENDS.filter((name) => wrongEntries.current[name]);
      if (wrong.length > 0) {
        throw refused(wrong, 'invalid');
      }

      const startedAt = onlyInstantOf(values.startedAt, timeZone);
      const endedAt = onlyInstantOf(values.endedAt, timeZone);
      if (startedAt === null || endedAt === null) {
        throw refused(ENDS.filter((name) => onlyInstantOf(values[name], timeZone) === null), 'clock_change');
      }

      // The entry counts as unconfirmed from the first moment, because the dialog can be closed before the answer.
      keepSent({ values });
      try {
        const activity = ACTIVITIES.find((name) => name === values.activity) ?? ACTIVITIES[0];
        const body = { activity, startedAt, endedAt, note: values.note.trim() || null };
        await send([orgId, id, 'time', body], (headers) => (
          unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/time-entries', { params: { path: { orgId, id } }, body, headers }))
        ));
      } catch (error) {
        // A refusal of the first try is an answer. Later only some refusals prove that the first try has not arrived.
        if (sent ? isSettled(error) : !isPassing(error)) {
          keepSent(null);
        }

        throw error;
      }

      keepSent(null);
      onClose();
    },
  });
  const isGivenUp = useRef(false);
  useEffect(() => {
    // The button for other time is gone with its message. The focus goes on to the first field, which is free now.
    if (sent === null && isGivenUp.current) {
      isGivenUp.current = false;
      document.getElementById(formId)?.querySelector<HTMLElement>('[role="combobox"]')?.focus();
    }
  }, [sent, formId]);
  const giveUp = () => {
    isGivenUp.current = true;
    keepSent(null);
  };
  const isUnconfirmed = sent !== null && !form.isPending;
  return (
    <EditDialog
      title={t('fieldWork.addTime')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved || isUnconfirmed}
      isSaving={form.isPending}
      saveLabel={isUnconfirmed ? t('fieldWork.sendAgain') : undefined}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      {isUnconfirmed && (
        <Banner
          status="warning"
          container="card"
          title={t('fieldWork.timeUnconfirmed')}
          description={t('fieldWork.timeUnconfirmedHelp')}
          endContent={<Button label={t('fieldWork.timeDiscard')} onClick={giveUp} />}
        />
      )}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('activity')}
            label={t('fieldWork.activity')}
            options={ACTIVITIES.map((value) => ({ value, label: t(`fieldWork.activities.${value}`) }))}
            isDisabled={sent !== null}
          />
          {ENDS.map((name) => {
            const { value, htmlName: _name, onChange, isRequired, ...status } = form.field(name);
            return (
              <DateAndTimeInput
                key={name}
                label={t(`fieldWork.${name}`)}
                description={t('workOrders.dueHelp', { zone: timeZone })}
                value={value}
                onChange={onChange}
                onEntryErrorChange={(error) => {
                  wrongEntries.current[name] = error !== null;
                }}
                isRequired={isRequired}
                isDisabled={sent !== null}
                {...status}
              />
            );
          })}
          <TextArea {...form.field('note')} label={t('fieldWork.note')} isDisabled={sent !== null} />
        </VStack>
      </form>
    </EditDialog>
  );
}

import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isPassing } from '../../api/queries';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { oneOf, useOrgId } from '../assets/assets';
import { minuteOf, readRecurrence, RECURRENCE_MODES, RECURRENCE_UNITS, timeOf, type RecurrenceRule, type RecurrenceState } from './repetition';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

const BAD_REQUEST = 400;
const FIRST_HOUR = '08:00';

const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;

const isSameRule = (one: RecurrenceRule, other: RecurrenceRule) => (
  one.mode === other.mode && one.unit === other.unit && one.every === other.every
  && one.localMinute === other.localMinute && one.endsOn === other.endsOn
);

interface Props { workOrder: WorkOrderDetails; state: RecurrenceState; onClose: () => void }

/** Sets how the work is made again. A change makes a new version of the rule, and work that exists already stays. */
export function RecurrenceDialog({ workOrder: { id, title, timeZone }, state, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  // What the person saw stays the base, also when the page behind has been read again.
  const [{ version, rule }] = useState(state);
  const isLost = useRef(false);
  // An input keeps a text that it cannot read to itself, so the form would send the value before it.
  const wrongEntries = useRef({ every: false, localMinute: false, endsOn: false });
  const watch = (name: keyof typeof wrongEntries.current) => (error: object | null) => {
    wrongEntries.current[name] = error !== null;
  };

  /** The server takes no key for this change, but it accepts a version once. So it can be asked whether a lost answer was a yes. */
  const hasArrived = async (sent: RecurrenceRule) => {
    const now = await readRecurrence(orgId, id);
    return now.version === version + 1 && now.rule !== null && isSameRule(now.rule, sent);
  };

  const form = useForm({
    initial: {
      mode: rule?.mode ?? 'Calendar', unit: rule?.unit ?? 'Month', every: String(rule?.every ?? 1),
      localMinute: rule && rule.localMinute !== null ? timeOf(rule.localMinute) : FIRST_HOUR, endsOn: rule?.endsOn ?? '',
    },
    required: ({ mode }) => (mode === 'Calendar' ? ['mode', 'every', 'unit', 'localMinute'] : ['mode', 'every', 'unit']),
    submit: async (values) => {
      const isByCalendar = values.mode === 'Calendar';
      const wrong = (['every', 'localMinute', 'endsOn'] as const)
        .filter((name) => wrongEntries.current[name] && (name !== 'localMinute' || isByCalendar));
      if (wrong.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(wrong.map((name) => [name, ['invalid']])));
      }

      const change: RecurrenceRule = {
        mode: oneOf(RECURRENCE_MODES, values.mode) ?? 'Calendar',
        unit: oneOf(RECURRENCE_UNITS, values.unit) ?? 'Month',
        every: Number(values.every),
        localMinute: isByCalendar ? minuteOf(values.localMinute) : null,
        endsOn: values.endsOn || null,
      };
      try {
        await unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/recurrence', { params: { path: { orgId, id } }, body: { version, ...change } }));
      } catch (error) {
        const isTaken = error instanceof ApiError && error.code === 'version.conflict';
        if (!(isTaken && isLost.current && await hasArrived(change))) {
          isLost.current ||= isPassing(error);
          void refresh();
          throw error;
        }
      }

      await refresh();
      onClose();
    },
  });
  const every = form.field('every');
  const { htmlName: _name, value: time, onChange: changeTime, ...timeField } = form.field('localMinute');
  return (
    <EditDialog
      title={t('workPage.recurrence')}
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
          <Selector
            {...form.field('mode')}
            label={t('workPage.mode')}
            description={t(form.values.mode === 'Closing' ? 'workPage.closingHelp' : 'workPage.calendarHelp')}
            options={RECURRENCE_MODES.map((value) => ({ value, label: t(`workPage.by${value}`) }))}
          />
          {/* Without limits here: the field would change a number out of range by itself, and the server says what is allowed. */}
          <NumberInput
            {...every}
            label={t('workPage.every')}
            value={every.value === '' ? null : Number(every.value)}
            onChange={(value) => form.set('every', value?.toString() ?? '')}
            onEntryErrorChange={watch('every')}
            isIntegerOnly
            hasClear
          />
          <Selector
            {...form.field('unit')}
            label={t('workPage.unit')}
            options={RECURRENCE_UNITS.map((value) => ({ value, label: t(`workPage.unit${value}`) }))}
          />
          {form.values.mode === 'Calendar' && (
            <TimeInput
              label={t('workPage.time')}
              description={t('workOrders.dueHelp', { zone: timeZone })}
              value={isTime(time) ? time : undefined}
              onChange={(value) => changeTime(value ?? '')}
              onEntryErrorChange={watch('localMinute')}
              {...timeField}
            />
          )}
          <DayInput
            label={t('workPage.endsOn')}
            description={t('workPage.endsOnHelp')}
            input={form.field('endsOn')}
            onEntryErrorChange={watch('endsOn')}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}

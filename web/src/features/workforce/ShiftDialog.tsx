import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { TimeInput, type TimeInputProps } from '@astryxdesign/core/TimeInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { minuteOf, timeOf } from '../workOrders/repetition';
import { joined, parted } from './choices';
import { nameOfWeekday, WEEKDAY_NUMBERS, WORKING_DAYS } from './weekdays';
import { useRefreshWorkforce, useSendWorkforce, type ShiftItem } from './workforce';

const BAD_REQUEST = 400;
const USUAL_START = 480;
const USUAL_END = 1020;
const ENDS = ['startMinute', 'endMinute'] as const;

const isTime = (text: string): text is NonNullable<TimeInputProps['value']> => minuteOf(text) !== null;

/** A shift of a site. One that ends before it starts goes on after midnight. */
export function ShiftDialog({ site, shift, onClose }: { site: string; shift: ShiftItem | null; onClose: () => void }) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const [start] = useState(shift);
  const wrong = useRef({ startMinute: false, endMinute: false });
  const form = useForm({
    initial: {
      name: start?.name ?? '',
      startMinute: timeOf(start?.startMinute ?? USUAL_START),
      endMinute: timeOf(start?.endMinute ?? USUAL_END),
      weekdays: joined(start?.weekdays ?? WORKING_DAYS),
    },
    required: ['name', 'startMinute', 'endMinute', 'weekdays'],
    submit: async (values) => {
      const [startMinute, endMinute] = [minuteOf(values.startMinute), minuteOf(values.endMinute)];
      const unread = ENDS.filter((name) => wrong.current[name] || minuteOf(values[name]) === null);
      if (startMinute === null || endMinute === null || unread.length > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(unread.map((name) => [name, ['invalid']])));
      }

      const weekdays = parted(values.weekdays).map(Number).sort((one, other) => one - other);
      const content = { name: values.name.trim(), startMinute, endMinute, weekdays };
      await send(['shift', orgId, site, start?.id, start?.version, content], (headers) => (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/shifts/{id}', {
          params: { path: { orgId, id: start.id } }, headers, body: { version: start.version, isActive: start.isActive, ...content },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/shifts', { params: { path: { orgId } }, headers, body: { facilityId: site, ...content } }))));
      onClose();
    },
  });
  const { value: days, onChange: changeDays, htmlName: _name, ...weekdays } = form.field('weekdays');
  return (
    <EditDialog
      title={t(start ? 'workforce.editShift' : 'workforce.addShift')}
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
          <TextInput {...form.field('name')} label={t('locations.name')} />
          {ENDS.map((end) => {
            const { value, onChange, htmlName: _end, ...more } = form.field(end);
            return (
              <TimeInput
                key={end}
                label={t(`workforce.${end}`)}
                {...(end === 'endMinute' && { description: t('workforce.nightHelp') })}
                value={isTime(value) ? value : undefined}
                onChange={(next) => onChange(next ?? '')}
                onEntryErrorChange={(error) => {
                  wrong.current[end] = error !== null;
                }}
                {...more}
              />
            );
          })}
          <MultiSelector
            {...weekdays}
            label={t('workforce.weekdays')}
            description={t('workforce.weekdaysHelp')}
            options={WEEKDAY_NUMBERS.map((day) => ({ value: String(day), label: nameOfWeekday(day, i18n.language) }))}
            value={parted(days)}
            onChange={(next) => changeDays(joined(next))}
            triggerDisplay="labels"
          />
        </VStack>
      </form>
    </EditDialog>
  );
}

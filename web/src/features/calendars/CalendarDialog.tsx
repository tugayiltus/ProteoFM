import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { timeZonesWith } from '../../shell/timeZones';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { readDays, readHours, useRefreshCalendars, WEEKDAYS, weekdayName, writeHours, type CalendarItem, type Weekday } from './calendars';

const INVALID = 400;
const USUAL_HOURS = '08:00-17:00';
const COPIES_OF_MONDAY = ['Tuesday', 'Wednesday', 'Thursday', 'Friday'] as const satisfies readonly Weekday[];

interface Props {
  /** The version that the form starts with, or null for a new calendar. */
  source: CalendarItem | null;
  onClose: () => void;
}

/** Changes a draft, or begins one: of a new calendar, or as the next version of a published one. */
export function CalendarDialog({ source, onClose }: Props) {
  const { t, i18n } = useTranslation();
  const { id: orgId, timeZone } = useSignedIn().organization;
  const refresh = useRefreshCalendars();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(source);
  const isDraft = start !== null && start.publishedAt === null;
  const hoursOf = (day: Weekday) => {
    const usual = day === 'Saturday' || day === 'Sunday' ? '' : USUAL_HOURS;
    return start ? writeHours(start.hours, day) : usual;
  };
  const form = useForm({
    initial: {
      name: start?.name ?? '',
      timeZone: start?.timeZone ?? timeZone,
      Monday: hoursOf('Monday'),
      Tuesday: hoursOf('Tuesday'),
      Wednesday: hoursOf('Wednesday'),
      Thursday: hoursOf('Thursday'),
      Friday: hoursOf('Friday'),
      Saturday: hoursOf('Saturday'),
      Sunday: hoursOf('Sunday'),
      holidays: start?.holidays.join('\n') ?? '',
    },
    required: ['name', 'timeZone'],
    // The server speaks of the whole week. Its error stands beside the first day.
    serverNames: { Monday: 'hours' },
    submit: async (values) => {
      const week = WEEKDAYS.map((day) => ({ day, hours: readHours(values[day], day) }));
      const holidays = readDays(values.holidays);
      const wrong = week.filter(({ hours }) => hours === null).map(({ day }) => [day === 'Monday' ? 'hours' : day, ['calendar.wrong_hours']]);
      if (wrong.length > 0 || holidays === null) {
        throw new ApiError(INVALID, 'validation.failed', {
          ...Object.fromEntries(wrong) as Record<string, string[]>,
          ...(holidays === null && { holidays: ['calendar.wrong_holidays'] }),
        });
      }

      const draft = { name: values.name.trim(), timeZone: values.timeZone, hours: week.flatMap(({ hours }) => hours ?? []), holidays };
      await (isDraft
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/sla/calendars/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...draft } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/sla/calendars', { params: { path: { orgId } }, body: { seriesId: start?.seriesId ?? null, ...draft } })));
      await refresh();
      onClose();
    },
  });
  const nextTitle = start ? t('calendars.nextTitle', { name: start.name }) : t('calendars.add');
  return (
    <EditDialog
      title={isDraft ? t('departments.editTitle', { name: start.name }) : nextTitle}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <Selector
            {...form.field('timeZone')}
            label={t('field.timeZone')}
            hasSearch
            options={timeZonesWith(start?.timeZone ?? timeZone)}
          />
          {WEEKDAYS.map((day) => (
            <VStack key={day} gap={2}>
              <TextInput {...form.field(day)} label={weekdayName(day, i18n.language)} description={t('calendars.hoursHelp')} />
              {day === 'Monday' && (
                <HStack>
                  <Button
                    label={t('calendars.copyMonday')}
                    onClick={() => COPIES_OF_MONDAY.forEach((copy) => form.set(copy, form.values.Monday))}
                  />
                </HStack>
              )}
            </VStack>
          ))}
          <TextArea {...form.field('holidays')} label={t('calendars.holidays')} description={t('calendars.holidaysHelp')} hasSpellCheck={false} />
        </VStack>
      </form>
    </EditDialog>
  );
}

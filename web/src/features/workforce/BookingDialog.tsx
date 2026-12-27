import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { BookingFields } from './BookingFields';
import { LoadPreview } from './LoadPreview';
import { endOf, minutesOf, questionOf, type OpenBooking, type Target } from './booking';
import { minutesBetween, type Placed, type PoolItem } from './schedule';
import { useMoments } from './useMoments';
import { useScheduleChanges } from './useScheduleChanges';
import { useRefreshWorkforce } from './workforce';

export interface BookingDialogProps {
  site: string;
  timeZone: string;
  target: Target;
  /** Shows the booking at its new place while the server decides. Null puts it back. */
  onPlace: (placed: Placed | null) => void;
  onDone: (text: string) => void;
  onClose: () => void;
}

/** Gives work a person and a time, or moves it to others. A drop and the keyboard end in the same dialog. */
export function BookingDialog({ subject, site, timeZone, target, onPlace, onDone, onClose }: BookingDialogProps & {
  subject: { item: Pick<PoolItem, 'estimateMinutes'> & Pick<OpenBooking, 'work'> } | { booking: Pick<OpenBooking, 'id' | 'version' | 'startsAt' | 'endsAt' | 'work'> };
}) {
  const { t } = useTranslation();
  const formId = useId();
  const { book, move } = useScheduleChanges();
  const refresh = useRefreshWorkforce();
  const { watch, read } = useMoments(['startsAt'], timeZone, { startsAt: target });
  // The version stays the one that the person saw, also when the board behind the dialog is read again.
  const [{ booking, work, length }] = useState(() => ('booking' in subject
    ? { booking: subject.booking, work: subject.booking.work, length: minutesBetween(subject.booking.startsAt, subject.booking.endsAt) }
    : { booking: null, work: subject.item.work, length: subject.item.estimateMinutes }));
  const form = useForm({
    initial: { membershipId: target.membershipId, startsAt: target.startsAt, minutes: length?.toString() ?? '' },
    required: ['membershipId', 'startsAt'],
    submit: async (values) => {
      const { startsAt } = read({ startsAt: values.startsAt });
      const { membershipId } = values;
      const minutes = minutesOf(values.minutes);
      if (booking) {
        onPlace({ id: booking.id, membershipId, startsAt, endsAt: endOf(startsAt, minutes ?? length ?? 0) });
        try {
          await move(booking.id, { version: booking.version, membershipId, startsAt, minutes });
        } finally {
          // What was saved is read by now. After a failure the booking is back at its old place, and the reason stands in the dialog.
          onPlace(null);
        }
      } else {
        await book({ workOrderId: work.id, workOrderVersion: work.version, membershipId, startsAt, minutes });
      }

      onDone(t(booking ? 'schedule.moved' : 'schedule.booked', { work: work.title }));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(booking ? 'schedule.move' : 'schedule.plan')}
      subtitle={`${work.number} · ${work.title}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(booking ? 'schedule.move' : 'schedule.plan')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {booking && <Text color="secondary">{t('schedule.stateStays')}</Text>}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <BookingFields site={site} timeZone={timeZone} field={form.field} watch={watch} />
          <LoadPreview question={questionOf(work.id, form.values, target, timeZone)} timeZone={timeZone} />
        </VStack>
      </form>
    </EditDialog>
  );
}

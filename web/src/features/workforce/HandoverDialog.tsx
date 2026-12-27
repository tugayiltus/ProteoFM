import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useAllTeams } from '../teams/teams';
import type { BookingDialogProps } from './BookingDialog';
import { BookingFields } from './BookingFields';
import { LoadPreview } from './LoadPreview';
import { endOf, minutesOf, questionOf, type OpenBooking } from './booking';
import { minutesBetween, useHandovers } from './schedule';
import { useMoments } from './useMoments';
import { useScheduleChanges } from './useScheduleChanges';
import { useRefreshWorkforce } from './workforce';

/** How the work came to its present shift. */
function Earlier({ workOrderId, timeZone }: { workOrderId: string; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = useHandovers(workOrderId);
  const name = (person: string | null) => person ?? t('schedule.nobody');
  return (
    <>
      <ProblemBanner error={error} />
      {data && data.length > 0 && (
        <List aria-label={t('schedule.earlierHandovers')} header={t('schedule.earlierHandovers')} density="compact" hasDividers>
          {data.map(({ id, fromName, toName, fromStartsAt, toStartsAt, reason, note, actorName, createdAt }) => (
            <ListItem
              key={id}
              label={t('schedule.handoverFromTo', { from: name(fromName), to: name(toName) })}
              description={(
                <VStack gap={0}>
                  <Text>{t('workforce.fromTo', { from: dateTimeIn(timeZone, fromStartsAt), to: dateTimeIn(timeZone, toStartsAt) })}</Text>
                  <Text>{reason}</Text>
                  {note && <Text>{note}</Text>}
                  <Text color="secondary">{t('schedule.handoverBy', { name: name(actorName), time: dateTimeIn(timeZone, createdAt) })}</Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
    </>
  );
}

/** Gives work to another shift with a reason. The work keeps its state and its recorded times. */
export function HandoverDialog({ booking: opened, site, timeZone, target, onPlace, onDone, onClose }: BookingDialogProps & { booking: OpenBooking }) {
  const { t } = useTranslation();
  const formId = useId();
  const canSeeTeams = isAllowedSomewhere(useSignedIn(), 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { handOver } = useScheduleChanges();
  const refresh = useRefreshWorkforce();
  const { watch, read } = useMoments(['startsAt'], timeZone, { startsAt: target });
  const [booking] = useState(opened);
  const { work } = booking;
  const length = minutesBetween(booking.startsAt, booking.endsAt);
  const form = useForm({
    initial: { membershipId: target.membershipId, startsAt: target.startsAt, minutes: String(length), teamId: '', reason: '', note: '' },
    required: ['membershipId', 'startsAt', 'reason'],
    submit: async (values) => {
      const { startsAt } = read({ startsAt: values.startsAt });
      const { membershipId } = values;
      const minutes = minutesOf(values.minutes);
      onPlace({ id: booking.id, membershipId, startsAt, endsAt: endOf(startsAt, minutes ?? length) });
      try {
        await handOver(booking.id, {
          version: booking.version, membershipId, startsAt, minutes,
          teamId: values.teamId || null, reason: values.reason.trim(), note: values.note.trim() || null,
        });
      } finally {
        onPlace(null);
      }

      onDone(t('schedule.handedOver', { work: work.title }));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('schedule.handover')}
      subtitle={`${work.number} · ${work.title}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('schedule.handover')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={teamsError} />
      <Text color="secondary">{t('schedule.handoverHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <BookingFields site={site} timeZone={timeZone} field={form.field} watch={watch} />
          <LoadPreview question={questionOf(work.id, form.values, target, timeZone)} timeZone={timeZone} />
          {canSeeTeams && (
            <Selector
              {...form.field('teamId')}
              label={t('approvals.team')}
              placeholder={t('schedule.sameTeam')}
              options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
              onChange={(next: string | null) => form.set('teamId', next ?? '')}
              hasClear
              hasSearch
            />
          )}
          <TextArea {...form.field('reason')} label={t('approvals.reason')} />
          <TextArea {...form.field('note')} label={t('fieldWork.note')} />
        </VStack>
      </form>
      <Earlier workOrderId={work.id} timeZone={timeZone} />
    </EditDialog>
  );
}

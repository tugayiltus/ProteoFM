import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { BookingFields } from '../workforce/BookingFields';
import { LoadPreview } from '../workforce/LoadPreview';
import { minutesOf, questionOf } from '../workforce/booking';
import { startAt, type Start } from '../workforce/schedule';
import { useMoments } from '../workforce/useMoments';
import { useRefreshWorkforce } from '../workforce/workforce';
import { useCandidates, type VisitCandidate } from './fieldService';
import { useMeasures } from './useMeasures';
import { useVisitChanges } from './useVisitChanges';

/** What is known of the work that somebody has to visit. */
export interface PlannedWork { id: string; number: string; title: string; version: number; estimateMinutes: number | null }

/** Who can go. The distance counts from the last place that the person gave, and its age stands beside it. */
function Candidates({ workOrderId, timeZone, onChoose }: { workOrderId: string; timeZone: string; onChoose: (candidate: VisitCandidate) => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { span, kilometers } = useMeasures();
  const { data, error } = useCandidates(workOrderId, null);
  return (
    <VStack gap={2}>
      <Text weight="semibold">{t('fieldService.candidates')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('fieldService.noCandidates')}</Text>}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('fieldService.candidates')}>
          {data.map((candidate) => {
            const { membershipId, name, earliestStart, bookedMinutes, distanceKilometers, positionAgeMinutes, positionSource, positionAt } = candidate;
            return (
              <ListItem
                key={membershipId}
                label={name}
                description={(
                  <VStack gap={0}>
                    <Text color="secondary">{t('fieldService.earliest', { time: dateTimeIn(timeZone, earliestStart) })}</Text>
                    <Text color="secondary">{t('fieldService.booked', { time: span(bookedMinutes) })}</Text>
                    <Text color="secondary">
                      {distanceKilometers === null || positionAgeMinutes === null
                        ? t('fieldService.noDistance')
                        : t('fieldService.distance', { distance: kilometers(distanceKilometers), age: span(positionAgeMinutes) })}
                    </Text>
                    {positionSource && positionAt && positionAgeMinutes !== null && (
                      <Text color="secondary">
                        {t(`fieldService.lastPosition.${positionSource}`, { time: dateTimeIn(timeZone, positionAt), age: span(positionAgeMinutes) })}
                      </Text>
                    )}
                  </VStack>
                )}
                endContent={<Button label={t('fieldService.choose', { name })} onClick={() => onChoose(candidate)}>{t('common.choose')}</Button>}
              />
            );
          })}
        </List>
      )}
      <Text color="secondary">{t('fieldService.notOffered')}</Text>
    </VStack>
  );
}

/** Sends somebody to the work at a time. Everything can be chosen with the keyboard, and no place of a person is needed. */
export function PlanVisitDialog({ work: shownWork, site, timeZone, start, onDone, onClose }: {
  work: PlannedWork; site: string; timeZone: string; start: Start; onDone: (title: string) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkforce();
  const { plan } = useVisitChanges();
  // The version stays the one that the person saw, also when the page behind the dialog is read again.
  const [work] = useState(shownWork);
  const [offered, setOffered] = useState(start);
  const { watch, read } = useMoments(['startsAt'], timeZone, { startsAt: offered });
  const form = useForm({
    initial: { membershipId: '', startsAt: start.startsAt, minutes: work.estimateMinutes?.toString() ?? '' },
    required: ['membershipId', 'startsAt'],
    submit: async ({ membershipId, startsAt, minutes }) => {
      await plan({ workOrderId: work.id, workOrderVersion: work.version, membershipId, ...read({ startsAt }), minutes: minutesOf(minutes) });
      onDone(work.title);
      onClose();
    },
  });
  const person = useRef<HTMLButtonElement>(null);
  const choose = ({ membershipId, earliestStart }: VisitCandidate) => {
    const next = startAt(earliestStart, timeZone);
    setOffered(next);
    form.set('membershipId', membershipId);
    form.set('startsAt', next.startsAt);
    // The fields stand below the whole list, so a choice would change nothing that is seen on a phone.
    person.current?.focus();
  };
  return (
    <EditDialog
      title={t('fieldService.planVisit')}
      subtitle={`${work.number} · ${work.title}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('fieldService.planVisit')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Candidates workOrderId={work.id} timeZone={timeZone} onChoose={choose} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <BookingFields site={site} timeZone={timeZone} field={form.field} watch={watch} personRef={person} />
          <LoadPreview question={questionOf(work.id, form.values, offered, timeZone)} timeZone={timeZone} />
        </VStack>
      </form>
    </EditDialog>
  );
}

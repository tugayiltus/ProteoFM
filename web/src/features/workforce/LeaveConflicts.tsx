import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { periodAddress } from '../maintenance/maintenance';
import { AssignAgain, type PlannedPiece } from './AssignAgain';
import type { LeaveConflict, LeaveImpact } from './workforce';

/** What a planner can plan again: work that they see. */
const pieceOf = ({ work, assigneeId, bookingId, bookingVersion, startsAt, endsAt }: LeaveConflict): PlannedPiece | null => work && {
  work,
  assigneeId,
  booking: bookingId !== null && bookingVersion !== null && startsAt !== null && endsAt !== null
    ? { id: bookingId, version: bookingVersion, startsAt, endsAt }
    : null,
};

function Subject({ conflict: { work, maintenance } }: { conflict: LeaveConflict }) {
  const { t } = useTranslation();
  if (work) {
    return <Link href={`/work-orders/${work.id}`}>{`${work.number} · ${work.title}`}</Link>;
  }

  return maintenance ? <Link href={periodAddress(maintenance)}>{maintenance.title}</Link> : <Text>{t('workforce.hiddenPlan')}</Text>;
}

function Deputies({ conflict: { work, maintenance, deputies, deputyCount } }: { conflict: LeaveConflict }) {
  const { t } = useTranslation();
  if (!work && !maintenance) {
    return null;
  }

  const more = deputyCount - deputies.length;
  const names = deputies.map(({ name }) => name).join(', ');
  return (
    <Text color="secondary">
      {deputies.length === 0 ? t('workforce.noDeputy') : [t('workforce.deputies', { names }), more > 0 && t('workforce.moreDeputies', { count: more })]
        .filter(Boolean).join(' ')}
    </Text>
  );
}

/** What is planned for the person on the days of the leave, the critical work marked, with the people who could do it instead. */
export function LeaveConflicts({ impact: { conflicts, total, critical, isComplete }, timeZone, onOpen }: {
  impact: LeaveImpact; timeZone: string; onOpen: (piece: PlannedPiece) => void;
}) {
  const { t } = useTranslation();
  const { day, dateTimeIn } = useDates();
  if (total === 0 && isComplete) {
    return <Text>{t('workforce.noConflict')}</Text>;
  }

  return (
    <VStack gap={3}>
      <Text>{t('workforce.conflicts', { count: total })}</Text>
      {critical > 0 && <Banner status="warning" container="card" title={t('workforce.criticalConflicts', { count: critical })} />}
      {!isComplete && <Banner status="info" container="card" title={t('workforce.conflictsCut')} />}
      <List aria-label={t('workforce.conflictList')} density="compact" hasDividers>
        {conflicts.map((conflict, index) => {
          const { bookingId, startsAt, endsAt, dueAt, work, maintenance, isCritical } = conflict;
          const piece = pieceOf(conflict);
          return (
            <ListItem
              key={bookingId ?? work?.id ?? (maintenance ? `${maintenance.planId}/${maintenance.periodOn}` : index)}
              label={<Subject conflict={conflict} />}
              description={(
                <VStack gap={1}>
                  {isCritical && <HStack><Badge variant="error" label={t('workforce.critical')} /></HStack>}
                  {maintenance && <Text color="secondary">{t('workforce.maintenanceOn', { day: day(maintenance.periodOn) })}</Text>}
                  {startsAt && endsAt && (
                    <Text color="secondary">{t('workforce.fromTo', { from: dateTimeIn(timeZone, startsAt), to: dateTimeIn(timeZone, endsAt) })}</Text>
                  )}
                  {dueAt && <Text color="secondary">{t('schedule.due', { time: dateTimeIn(timeZone, dueAt) })}</Text>}
                  <Deputies conflict={conflict} />
                  {piece && <AssignAgain piece={piece} onOpen={onOpen} />}
                </VStack>
              )}
            />
          );
        })}
      </List>
    </VStack>
  );
}

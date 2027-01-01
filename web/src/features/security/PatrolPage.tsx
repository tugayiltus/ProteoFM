import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { placeName } from '../assets/assets';
import { ConfirmPlace } from '../cleaning/ConfirmPlace';
import { LeaveOutDialog } from '../cleaning/LeaveOutDialog';
import { inspectionAddress } from '../inspections/inspections';
import { ROUND_COLORS } from '../inspections/rounds';
import { WRITTEN } from './desk';
import { patrolRouteAddress } from './patrolRoutes';
import { PATROLS_ADDRESS, usePatrol, usePatrolSteps, type PatrolDetails, type PatrolPoint } from './patrols';

/** What is to be done now: the next point in its order, with the ways to go on. */
function NextPoint({ patrol, point, onLeaveOut }: { patrol: string; point: PatrolPoint; onLeaveOut: () => void }) {
  const { t } = useTranslation();
  const { visit } = usePatrolSteps(patrol);
  const { id, path, hint, procedure, assigneeName, inspectionId, canOpen, canSettle } = point.stop;
  return (
    <SettingsGroup title={t('patrols.next')} help={t('patrols.nextHelp')}>
      <VStack gap={1}>
        <Text weight="semibold">{placeName(path)}</Text>
        <Text>{procedure.title}</Text>
        {hint && <Text style={WRITTEN}>{hint}</Text>}
      </VStack>
      {inspectionId && <HStack><Button label={t('patrols.goOn')} variant="primary" size="lg" href={inspectionAddress(inspectionId)} /></HStack>}
      {canOpen && <ConfirmPlace key={id} confirm={(code) => visit(id, code)} />}
      {!canOpen && !inspectionId && <Text color="secondary">{t('patrols.waitsFor', { name: assigneeName ?? '–' })}</Text>}
      {canSettle && <HStack><Button label={t('cleaningRounds.leaveOut')} onClick={onLeaveOut} /></HStack>}
    </SettingsGroup>
  );
}

/** What became of a point. A late visit does not take back that the point was missed, so both can stand here. */
function PointState({ point: { stop, visitedAt, visitedByName, missedReason, raisedAt }, timeZone }: { point: PatrolPoint; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { inspectionId, outcomeReason, outcomeByName, outcomeAt } = stop;
  return (
    <VStack gap={1}>
      <Text type="supporting">{[stop.procedure.title, stop.assigneeName].filter(Boolean).join(' · ')}</Text>
      <HStack gap={2} wrap="wrap">
        {visitedAt && <Badge variant="success" label={t('patrols.wasVisited')} />}
        {missedReason && <Badge variant="warning" label={t(missedReason === 'LeftOut' ? 'cleaningRounds.leftOut' : 'patrols.wasMissed')} />}
        {!visitedAt && !missedReason && <Badge variant="neutral" label={t('inspectionRounds.notYet')} />}
      </HStack>
      {visitedAt && <Text type="supporting">{t('cleaningRounds.confirmed', { name: visitedByName ?? '–', time: dateTimeIn(timeZone, visitedAt) })}</Text>}
      {outcomeReason && <Text type="supporting" style={WRITTEN}>{outcomeReason}</Text>}
      {outcomeAt && <Text type="supporting">{t('cleaningRounds.leftOutBy', { name: outcomeByName ?? '–', time: dateTimeIn(timeZone, outcomeAt) })}</Text>}
      {raisedAt && <Text type="supporting">{t('patrols.raised', { time: dateTimeIn(timeZone, raisedAt) })}</Text>}
      {inspectionId && (
        <HStack>
          <Link href={inspectionAddress(inspectionId)} aria-label={t('patrols.answersOf', { place: placeName(stop.path) })}>{t('patrols.answers')}</Link>
        </HStack>
      )}
    </VStack>
  );
}

function Points({ patrol: { item, points } }: { patrol: PatrolDetails }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('patrolRoutes.points')}</Heading>
      <List aria-label={t('patrolRoutes.points')} hasDividers>
        {points.map((one) => (
          <ListItem
            key={one.stop.id}
            label={<Text>{`${one.stop.position}. ${placeName(one.stop.path)}`}</Text>}
            description={<PointState point={one} timeZone={item.round.timeZone} />}
          />
        ))}
      </List>
    </VStack>
  );
}

function Facts({ patrol: { item: { round, shift, visited, missed }, createdByName } }: { patrol: PatrolDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const time = (instant: string) => `${dateTimeIn(round.timeZone, instant)} (${round.timeZone})`;
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={ROUND_COLORS[round.state]} label={t(`inspectionRounds.states.${round.state}`)} />
        <Text>{t('patrols.visited', { visited, all: round.checkpoints })}</Text>
        {missed > 0 && <Badge variant="warning" label={t('patrols.missedPoints', { count: missed })} />}
      </HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('patrolRoutes.one')}><Link href={patrolRouteAddress(round.programId)}>{round.programName}</Link></MetadataListItem>
        <MetadataListItem label={t('members.site')}>{round.facilityName}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.shift')}>{shift}</MetadataListItem>
        {round.teamName && <MetadataListItem label={t('approvals.team')}>{round.teamName}</MetadataListItem>}
        {createdByName && <MetadataListItem label={t('inspectionRounds.byHand')}>{createdByName}</MetadataListItem>}
        <MetadataListItem label={t('inspectionRounds.from')}>{time(round.startsAt)}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{time(round.dueAt)}</MetadataListItem>
        {round.startedAt && <MetadataListItem label={t('cleaningRounds.timeIn')}>{time(round.startedAt)}</MetadataListItem>}
        {round.finishedAt && <MetadataListItem label={t('cleaningRounds.timeOut')}>{time(round.finishedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Patrol({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = usePatrol(id);
  const { leaveOut, refresh } = usePatrolSteps(id);
  const [hasSaved, setHasSaved] = useState(false);
  const [isLeavingOut, setIsLeavingOut] = useState(false);
  const next = data?.points.find(({ stop }) => stop.id === data.nextCheckpointId);
  const close = () => setIsLeavingOut(false);
  // With the last point its button goes too, and the dialog can close before or after it.
  useFocusAfter(isLeavingOut || (next?.stop.canSettle ?? false));
  return (
    <Page title={data?.item.round.programName ?? t('patrols.one')} actions={<Link href={PATROLS_ADDRESS}>{t('patrols.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSaved && <Done text={t('common.saved')} />}
          {data.item.round.state === 'Missed' && <Banner status="warning" container="card" title={t('patrols.missedHelp')} />}
          <DetailColumns rest={<Facts patrol={data} />}>
            {next && <NextPoint patrol={id} point={next} onLeaveOut={() => setIsLeavingOut(true)} />}
            <Points patrol={data} />
          </DetailColumns>
          {isLeavingOut && next && (
            <LeaveOutDialog
              place={placeName(next.stop.path)}
              help={t('patrols.leaveOutHelp')}
              leaveOut={(reason) => leaveOut(next.stop.id, reason)}
              onLeftOut={() => {
                setHasSaved(true);
                close();
              }}
              onReload={() => void refresh()}
              onClose={close}
            />
          )}
        </VStack>
      )}
    </Page>
  );
}

/** One patrol, first of all for the phone of the guard. What to do now stands on top. */
export default function PatrolPage() {
  const { id = '' } = useParams();
  return <Patrol key={id} id={id} />;
}

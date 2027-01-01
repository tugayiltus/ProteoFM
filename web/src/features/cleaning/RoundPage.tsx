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
import { workOrderAddress } from '../workOrders/workOrders';
import { CheckDialog } from './CheckDialog';
import { ConfirmPlace } from './ConfirmPlace';
import { LeaveOutDialog } from './LeaveOutDialog';
import { programAddress } from './programs';
import { placeWorkAddress, ROUND_COLORS, roundAddress, ROUNDS_ADDRESS, useRound, useRoundSteps, type RoundDetails, type RoundPlace } from './rounds';

/** Text that a person wrote keeps its lines and never makes the page wider. */
const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

/** What is to be done now: the next place in its order, with the ways to go on. */
function NextPlace({ round, place, onLeaveOut }: { round: string; place: RoundPlace; onLeaveOut: () => void }) {
  const { t } = useTranslation();
  const { confirm } = useRoundSteps(round);
  const { id, path, hint, procedure, assigneeName, inspectionId, canOpen, canSettle } = place.stop;
  return (
    <SettingsGroup title={t('cleaningRounds.next')} help={t('cleaningRounds.nextHelp')}>
      <VStack gap={1}>
        <Text weight="semibold">{placeName(path)}</Text>
        <Text>{procedure.title}</Text>
        {hint && <Text style={WRITTEN}>{hint}</Text>}
      </VStack>
      {inspectionId && <HStack><Button label={t('cleaningRounds.goOn')} variant="primary" size="lg" href={placeWorkAddress(inspectionId)} /></HStack>}
      {canOpen && <ConfirmPlace key={id} confirm={(code) => confirm(id, code)} />}
      {!canOpen && !inspectionId && <Text color="secondary">{t('cleaningRounds.waitsFor', { name: assigneeName ?? '–' })}</Text>}
      {canSettle && <HStack><Button label={t('cleaningRounds.leaveOut')} onClick={onLeaveOut} /></HStack>}
    </SettingsGroup>
  );
}

function PlaceBadge({ stop: { outcome, inspectionStatus, isNonconforming } }: RoundPlace) {
  const { t } = useTranslation();
  if (outcome) {
    return <Badge variant="warning" label={t('cleaningRounds.leftOut')} />;
  }

  if (inspectionStatus === 'HandedIn') {
    return <Badge variant={isNonconforming ? 'error' : 'success'} label={t(isNonconforming ? 'cleaningRounds.nonconforming' : 'cleaningRounds.cleaned')} />;
  }

  return <Badge variant={inspectionStatus ? 'info' : 'neutral'} label={t(inspectionStatus ? 'cleaningRounds.begun' : 'cleaningRounds.notYet')} />;
}

/** What became of a place, in words, and where its proof and its follow-up work are. */
function PlaceState({ place, timeZone }: { place: RoundPlace; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { stop, confirmedAt, confirmedByName, followUpWorkOrderId } = place;
  const { inspectionId, outcomeReason, outcomeByName, outcomeAt } = stop;
  return (
    <VStack gap={1}>
      <Text type="supporting">{[stop.procedure.title, stop.assigneeName].filter(Boolean).join(' · ')}</Text>
      <HStack><PlaceBadge {...place} /></HStack>
      {confirmedAt && (
        <Text type="supporting">{t('cleaningRounds.confirmed', { name: confirmedByName ?? '–', time: dateTimeIn(timeZone, confirmedAt) })}</Text>
      )}
      {outcomeReason && <Text type="supporting" style={WRITTEN}>{outcomeReason}</Text>}
      {outcomeAt && <Text type="supporting">{t('cleaningRounds.leftOutBy', { name: outcomeByName ?? '–', time: dateTimeIn(timeZone, outcomeAt) })}</Text>}
      {(inspectionId ?? followUpWorkOrderId) && (
        <HStack gap={4} wrap="wrap">
          {inspectionId && (
            <Link href={placeWorkAddress(inspectionId)} aria-label={t('cleaningRounds.proofOf', { place: placeName(stop.path) })}>{t('cleaningRounds.proof')}</Link>
          )}
          {followUpWorkOrderId && (
            <Link href={workOrderAddress(followUpWorkOrderId)} aria-label={t('cleaningRounds.followUpOf', { place: placeName(stop.path) })}>
              {t('cleaningRounds.followUp')}
            </Link>
          )}
        </HStack>
      )}
    </VStack>
  );
}

function Places({ round: { item, checkpoints } }: { round: RoundDetails }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('cleaningRounds.places')}</Heading>
      <List aria-label={t('cleaningRounds.places')} hasDividers>
        {checkpoints.map((one) => (
          <ListItem
            key={one.stop.id}
            label={<Text>{`${one.stop.position}. ${placeName(one.stop.path)}`}</Text>}
            description={<PlaceState place={one} timeZone={item.round.timeZone} />}
          />
        ))}
      </List>
    </VStack>
  );
}

/** The rounds that came out of this one, and the one that it came out of. */
function Related({ round: { item, makeUpRoundId, againRoundId } }: { round: RoundDetails }) {
  const { t } = useTranslation();
  if (!makeUpRoundId && !againRoundId && !item.repeatsRoundId) {
    return null;
  }

  return (
    <SettingsGroup title={t('cleaningRounds.related')}>
      <VStack gap={2}>
        {item.repeats && <Text>{t(`cleaningRounds.repeats.${item.repeats}`)}</Text>}
        {item.repeatsRoundId && <Link href={roundAddress(item.repeatsRoundId)}>{t('cleaningRounds.earlier')}</Link>}
        {makeUpRoundId && <Link href={roundAddress(makeUpRoundId)}>{t(item.state === 'Missed' ? 'cleaningRounds.makeUpAll' : 'cleaningRounds.makeUp')}</Link>}
        {againRoundId && <Link href={roundAddress(againRoundId)}>{t('cleaningRounds.againRound')}</Link>}
      </VStack>
    </SettingsGroup>
  );
}

function Check({ round: { item, check, canCheck }, onCheck }: { round: RoundDetails; onCheck: () => void }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  if (!check && !canCheck) {
    return null;
  }

  return (
    <SettingsGroup title={t('cleaningRounds.check')} {...(canCheck && { help: t('cleaningRounds.checkHelp') })}>
      {canCheck && <HStack><Button label={t('cleaningRounds.checkNow')} variant="primary" onClick={onCheck} /></HStack>}
      {check && (
        <VStack gap={1}>
          <HStack><Badge variant={check.verdict === 'Accepted' ? 'success' : 'warning'} label={t(`cleaningRounds.verdicts.${check.verdict}`)} /></HStack>
          {check.reason && <Text style={WRITTEN}>{check.reason}</Text>}
          <Text type="supporting">
            {t('cleaningRounds.checkedBy', { name: check.checkedByName ?? '–', time: dateTimeIn(item.round.timeZone, check.checkedAt) })}
          </Text>
        </VStack>
      )}
    </SettingsGroup>
  );
}

function Facts({ round: { item, createdByName } }: { round: RoundDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { state, zoneName, shift, products, equipment, round } = item;
  const time = (instant: string) => `${dateTimeIn(round.timeZone, instant)} (${round.timeZone})`;
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={ROUND_COLORS[state]} label={t(`cleaningRounds.states.${state}`)} />
        <Text>{t('cleaningRounds.progress', { cleaned: item.cleaned, all: round.checkpoints })}</Text>
      </HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('cleaningPrograms.products')}>{products.join(', ') || '–'}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.equipment')}>{equipment.join(', ') || '–'}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.zone')}>{zoneName}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.shift')}>{shift}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.one')}><Link href={programAddress(round.programId)}>{round.programName}</Link></MetadataListItem>
        <MetadataListItem label={t('members.site')}>{round.facilityName}</MetadataListItem>
        {round.teamName && <MetadataListItem label={t('approvals.team')}>{round.teamName}</MetadataListItem>}
        {createdByName && <MetadataListItem label={t('cleaningRounds.byHand')}>{createdByName}</MetadataListItem>}
        <MetadataListItem label={t('cleaningRounds.from')}>{time(round.startsAt)}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{time(round.dueAt)}</MetadataListItem>
        {round.startedAt && <MetadataListItem label={t('cleaningRounds.timeIn')}>{time(round.startedAt)}</MetadataListItem>}
        {round.finishedAt && <MetadataListItem label={t('cleaningRounds.timeOut')}>{time(round.finishedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Round({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useRound(id);
  const { leaveOut, refresh } = useRoundSteps(id);
  const [hasSaved, setHasSaved] = useState(false);
  const [dialog, setDialog] = useState<'leaveOut' | 'check' | null>(null);
  const next = data?.checkpoints.find(({ stop }) => stop.id === data.nextCheckpointId);
  const close = () => setDialog(null);
  const finish = () => {
    setHasSaved(true);
    close();
  };
  // With the last step its button goes too, and the dialog can close before or after it.
  useFocusAfter(dialog !== null || (next?.stop.canSettle ?? false) || (data?.canCheck ?? false));
  return (
    <Page title={data?.item.round.programName ?? t('cleaningRounds.one')} actions={<Link href={ROUNDS_ADDRESS}>{t('cleaningRounds.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSaved && <Done text={t('common.saved')} />}
          {data.item.state === 'Missed' && (
            <Banner
              status="warning"
              container="card"
              title={t(data.makeUpRoundId ? 'cleaningRounds.missedMadeUp' : 'cleaningRounds.missedHelp')}
            />
          )}
          {data.item.state === 'Incomplete' && (
            <Banner
              status="warning"
              container="card"
              title={t('cleaningRounds.incomplete', { cleaned: data.item.cleaned, all: data.item.round.checkpoints })}
            />
          )}
          <DetailColumns rest={<Facts round={data} />}>
            {next && <NextPlace round={id} place={next} onLeaveOut={() => setDialog('leaveOut')} />}
            <Check round={data} onCheck={() => setDialog('check')} />
            <Related round={data} />
            <Places round={data} />
          </DetailColumns>
          {dialog === 'leaveOut' && next && (
            <LeaveOutDialog
              place={placeName(next.stop.path)}
              help={t('cleaningRounds.leaveOutHelp')}
              leaveOut={(reason) => leaveOut(next.stop.id, reason)}
              onLeftOut={finish}
              onReload={() => void refresh()}
              onClose={close}
            />
          )}
          {dialog === 'check' && <CheckDialog round={data} onChecked={finish} onClose={close} />}
        </VStack>
      )}
    </Page>
  );
}

/** One cleaning round, first of all for the phone of the person who cleans. What to do now stands on top. */
export default function RoundPage() {
  const { id = '' } = useParams();
  return <Round key={id} id={id} />;
}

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
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { assetEntry, placeName } from '../assets/assets';
import { ResultBadge } from './ResultBadge';
import { SettleDialog } from './SettleDialog';
import { inspectionAddress, STATUS_COLORS } from './inspections';
import { programAddress } from './programs';
import { ROUND_COLORS, ROUNDS_ADDRESS, useRound, useRoundSteps, type RoundCheckpoint, type RoundDetails } from './rounds';

/** What is to be done now: the next checkpoint in its order, with the ways to go on. */
function NextStep({ round, checkpoint, isSettling, onSettling, onSettled }: {
  round: string; checkpoint: RoundCheckpoint; isSettling: boolean; onSettling: (isSettling: boolean) => void; onSettled: () => void;
}) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { open } = useRoundSteps(round);
  const { id, path, asset, hint, procedure, assigneeName, inspectionId, canOpen, canSettle } = checkpoint;
  const begin = useMutation({
    mutationFn: async () => {
      const inspection = await open(id);
      if (inspection) {
        await navigate(inspectionAddress(inspection));
      }
    },
  });
  return (
    <SettingsGroup title={t('inspectionRounds.next')} help={t('inspectionRounds.nextHelp')}>
      <VStack gap={1}>
        <Text weight="semibold">{placeName(path)}</Text>
        {asset && <Text>{assetEntry(t, asset).label}</Text>}
        <Text>{procedure.title}</Text>
        {hint && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{hint}</Text>}
      </VStack>
      <ProblemBanner error={begin.error} />
      <Unconfirmed error={begin.error} />
      <VStack gap={2}>
        {canOpen && <Button label={t('inspectionRounds.open')} variant="primary" isLoading={begin.isPending} onClick={() => begin.mutate()} />}
        {inspectionId && <Button label={t('inspectionRounds.goOn')} variant="primary" href={inspectionAddress(inspectionId)} />}
        {!canOpen && !inspectionId && <Text color="secondary">{t('inspectionRounds.waitsFor', { name: assigneeName ?? '–' })}</Text>}
        {canSettle && <Button label={t('inspectionRounds.settle')} onClick={() => onSettling(true)} />}
      </VStack>
      {isSettling && (
        <SettleDialog
          round={round}
          checkpoint={checkpoint}
          onSettled={() => {
            onSettling(false);
            onSettled();
          }}
          onClose={() => onSettling(false)}
        />
      )}
    </SettingsGroup>
  );
}

/** What became of a checkpoint, in words. */
function CheckpointState({ checkpoint, timeZone }: { checkpoint: RoundCheckpoint; timeZone: string }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { outcome, outcomeReason, outcomeByName, outcomeAt, inspectionStatus, isNonconforming, score } = checkpoint;
  if (outcome) {
    return (
      <VStack gap={0}>
        <HStack><Badge variant={outcome === 'LeftOut' ? 'warning' : 'neutral'} label={t(`inspectionRounds.outcomes.${outcome}`)} /></HStack>
        <Text type="supporting" style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{outcomeReason}</Text>
        {outcomeAt && <Text type="supporting">{t('inspections.answered', { name: outcomeByName ?? '–', time: dateTimeIn(timeZone, outcomeAt) })}</Text>}
      </VStack>
    );
  }

  if (inspectionStatus === 'HandedIn') {
    return <ResultBadge isNonconforming={isNonconforming} score={score} />;
  }

  return (
    <HStack>
      {inspectionStatus
        ? <Badge variant={STATUS_COLORS[inspectionStatus]} label={t(`inspections.states.${inspectionStatus}`)} />
        : <Badge variant="neutral" label={t('inspectionRounds.notYet')} />}
    </HStack>
  );
}

function Checkpoints({ round: { item, checkpoints } }: { round: RoundDetails }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('inspectionRounds.checkpoints')}</Heading>
      <List aria-label={t('inspectionRounds.checkpoints')} hasDividers>
        {checkpoints.map((one) => (
          <ListItem
            key={one.id}
            label={<Text>{`${one.position}. ${placeName(one.path)}`}</Text>}
            {...(one.inspectionId && { href: inspectionAddress(one.inspectionId) })}
            description={(
              <VStack gap={1}>
                <Text type="supporting">{[one.asset?.name, one.procedure.title, one.assigneeName].filter(Boolean).join(' · ')}</Text>
                <CheckpointState checkpoint={one} timeZone={item.timeZone} />
              </VStack>
            )}
          />
        ))}
      </List>
    </VStack>
  );
}

function Facts({ round: { item, createdByName } }: { round: RoundDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { state, programId, programName, facilityName, teamName, timeZone, startsAt, dueAt, startedAt, finishedAt, periodOn } = item;
  const time = (instant: string) => `${dateTimeIn(timeZone, instant)} (${timeZone})`;
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={ROUND_COLORS[state]} label={t(`inspectionRounds.states.${state}`)} />
        <Text>{t('inspectionRounds.settled', { settled: item.settled, all: item.checkpoints })}</Text>
      </HStack>
      {state === 'Finished' && <ResultBadge isNonconforming={item.isNonconforming} score={item.score} />}
      {state === 'Finished' && item.score === null && <Text color="secondary">{t('inspectionRounds.noScore')}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('inspectionPrograms.one')}><Link href={programAddress(programId)}>{programName}</Link></MetadataListItem>
        <MetadataListItem label={t('members.site')}>{facilityName}</MetadataListItem>
        {teamName && <MetadataListItem label={t('approvals.team')}>{teamName}</MetadataListItem>}
        {periodOn === null && <MetadataListItem label={t('inspectionRounds.byHand')}>{createdByName ?? '–'}</MetadataListItem>}
        <MetadataListItem label={t('inspectionRounds.from')}>{time(startsAt)}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{time(dueAt)}</MetadataListItem>
        {startedAt && <MetadataListItem label={t('inspections.timeIn')}>{time(startedAt)}</MetadataListItem>}
        {finishedAt && <MetadataListItem label={t('inspections.timeOut')}>{time(finishedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

function Round({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useRound(id);
  const [hasSettled, setHasSettled] = useState(false);
  const [isSettling, setIsSettling] = useState(false);
  const next = data?.checkpoints.find((one) => one.id === data.nextCheckpointId);
  // With the last checkpoint the buttons go too, and the dialog can close before or after them.
  useFocusAfter(isSettling || (next?.canSettle ?? false));
  return (
    <Page title={data?.item.programName ?? t('inspectionRounds.one')} actions={<Link href={ROUNDS_ADDRESS}>{t('inspectionRounds.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSettled && <Done text={t('common.saved')} />}
          {data.item.state === 'Missed' && <Banner status="warning" container="card" title={t('inspectionRounds.missedHelp')} />}
          <DetailColumns rest={<Facts round={data} />}>
            {next && (
              <NextStep
                round={id}
                checkpoint={next}
                isSettling={isSettling}
                onSettling={setIsSettling}
                onSettled={() => setHasSettled(true)}
              />
            )}
            <Checkpoints round={data} />
          </DetailColumns>
        </VStack>
      )}
    </Page>
  );
}

/** One round, first of all for the phone of the person who walks it. What to do now stands on top. */
export default function RoundPage() {
  const { id = '' } = useParams();
  return <Round key={id} id={id} />;
}

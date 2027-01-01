import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { timeOf } from '../workOrders/repetition';
import { editProgramAddress, PROGRAMS_ADDRESS, useProgram, useProgramChanges, type ProgramDetails } from './programs';
import { roundAddress, ROUNDS_ADDRESS } from './rounds';

/** The month of a number needs a year for its name, and any will do. */
const ANY_YEAR = 2000;

/** Begins a round now, beside those that the program makes by itself. */
function StartRound({ id }: { id: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { startRound } = useProgramChanges();
  const roundsOfProgram = `${ROUNDS_ADDRESS}?program=${id}`;
  const start = useMutation({
    mutationFn: async () => {
      const round = await startRound(id);
      await navigate(round ? roundAddress(round) : roundsOfProgram);
    },
  });
  return (
    <SettingsGroup title={t('cleaningPrograms.byHand')} help={t('cleaningPrograms.byHandHelp')}>
      <ProblemBanner error={start.error} />
      <Unconfirmed error={start.error} />
      <HStack><Button label={t('cleaningPrograms.start')} variant="primary" isLoading={start.isPending} onClick={() => start.mutate()} /></HStack>
    </SettingsGroup>
  );
}

function Terms({ program: { program: { item, terms }, cleaning, zoneName } }: { program: ProgramDetails }) {
  const { t, i18n } = useTranslation();
  const { day, dateTimeIn } = useDates();
  const { isActive, facilityName, teamName, nextAt, timeZone } = item;
  const month = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  const monthNames = terms.months.map((one) => month.format(new Date(Date.UTC(ANY_YEAR, one - 1))));
  return (
    <SettingsGroup title={t('cleaningPrograms.terms')}>
      <HStack><Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'cleaningPrograms.active' : 'cleaningPrograms.inactive')} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('cleaningPrograms.zone')}>{zoneName}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.shift')}>{cleaning.shift}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.products')}>{cleaning.products.join(', ') || '–'}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.equipment')}>{cleaning.equipment.join(', ') || '–'}</MetadataListItem>
        <MetadataListItem label={t('members.site')}>{facilityName}</MetadataListItem>
        <MetadataListItem label={t('approvals.team')}>{teamName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.next')}>{nextAt ? dateTimeIn(timeZone, nextAt) : '–'}</MetadataListItem>
        <MetadataListItem label={t('workPage.interval')}>{t(`workPage.distance${terms.unit}`, { count: terms.every })}</MetadataListItem>
        <MetadataListItem label={t('workPage.time')}>{`${timeOf(terms.localMinute)} (${timeZone})`}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.window')}>{t('maintenance.duration', { count: terms.windowMinutes })}</MetadataListItem>
        <MetadataListItem label={t('maintenance.startsOn')}>{day(terms.startsOn)}</MetadataListItem>
        <MetadataListItem label={t('workPage.endsOn')}>{terms.endsOn ? day(terms.endsOn) : '–'}</MetadataListItem>
        <MetadataListItem label={t('maintenance.months')}>{monthNames.join(', ') || t('maintenance.everyMonth')}</MetadataListItem>
        <MetadataListItem label={t('maintenance.skippedDays')}>{terms.skippedDays.map(day).join(', ') || '–'}</MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

function Places({ program: { program: { terms, labels } } }: { program: ProgramDetails }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('cleaningRounds.places')}</Heading>
      <List aria-label={t('cleaningRounds.places')} hasDividers>
        {labels.map(({ path, procedureTitle, assigneeName }, index) => {
          const hint = terms.checkpoints[index]?.hint;
          return (
            <ListItem
              key={`${index}`}
              label={<Text>{`${index + 1}. ${placeName(path)}`}</Text>}
              description={(
                <VStack gap={0}>
                  <Text type="supporting">{[procedureTitle, assigneeName].filter(Boolean).join(' · ')}</Text>
                  {hint && <Text type="supporting" style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{hint}</Text>}
                </VStack>
              )}
            />
          );
        })}
      </List>
    </VStack>
  );
}

/** One program: when its rounds come, and what they visit in which order. */
export default function ProgramPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useProgram(id);
  return (
    <Page
      title={data?.program.item.name ?? t('cleaningPrograms.one')}
      actions={(
        <>
          {data?.program.canChange && <Button label={t('cleaningPrograms.edit')} href={editProgramAddress(id)} />}
          <Link href={PROGRAMS_ADDRESS}>{t('cleaningPrograms.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <DetailColumns rest={<Terms program={data} />}>
          {data.program.canStart && <StartRound key={id} id={id} />}
          <Link href={`${ROUNDS_ADDRESS}?program=${id}`}>{t('cleaningPrograms.rounds')}</Link>
          <Places program={data} />
        </DetailColumns>
      )}
    </Page>
  );
}

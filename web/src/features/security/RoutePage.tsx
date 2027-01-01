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
import { WRITTEN } from './desk';
import { editPatrolRouteAddress, PATROL_ROUTES_ADDRESS, usePatrolRoute, usePatrolRouteSteps, type RouteDetails } from './patrolRoutes';
import { patrolAddress, PATROLS_ADDRESS } from './patrols';

/** The month of a number needs a year for its name, and any will do. */
const ANY_YEAR = 2000;

const patrolsOf = (id: string) => `${PATROLS_ADDRESS}?route=${id}`;

/** Begins a patrol now, beside those that the route makes by itself. */
function StartPatrol({ id }: { id: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { start } = usePatrolRouteSteps();
  const beginning = useMutation({
    mutationFn: async () => {
      const patrol = await start(id);
      await navigate(patrol ? patrolAddress(patrol.id) : patrolsOf(id));
    },
  });
  return (
    <SettingsGroup title={t('patrolRoutes.byHand')} help={t('patrolRoutes.byHandHelp')}>
      <ProblemBanner error={beginning.error} />
      <Unconfirmed error={beginning.error} />
      <HStack><Button label={t('patrolRoutes.start')} variant="primary" isLoading={beginning.isPending} onClick={() => beginning.mutate()} /></HStack>
    </SettingsGroup>
  );
}

function Terms({ route: { program: { item, terms }, patrol } }: { route: RouteDetails }) {
  const { t, i18n } = useTranslation();
  const { day, dateTimeIn } = useDates();
  const { isActive, facilityName, teamName, nextAt, timeZone } = item;
  const month = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  const monthNames = terms.months.map((one) => month.format(new Date(Date.UTC(ANY_YEAR, one - 1))));
  return (
    <SettingsGroup title={t('patrolRoutes.terms')}>
      <HStack><Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'cleaningPrograms.active' : 'cleaningPrograms.inactive')} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('members.site')}>{facilityName}</MetadataListItem>
        <MetadataListItem label={t('cleaningPrograms.shift')}>{patrol.shift}</MetadataListItem>
        <MetadataListItem label={t('approvals.team')}>{teamName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('patrolRoutes.next')}>{nextAt ? dateTimeIn(timeZone, nextAt) : '–'}</MetadataListItem>
        <MetadataListItem label={t('workPage.interval')}>{t(`workPage.distance${terms.unit}`, { count: terms.every })}</MetadataListItem>
        <MetadataListItem label={t('workPage.time')}>{`${timeOf(terms.localMinute)} (${timeZone})`}</MetadataListItem>
        <MetadataListItem label={t('patrolRoutes.window')}>{t('maintenance.duration', { count: terms.windowMinutes })}</MetadataListItem>
        <MetadataListItem label={t('maintenance.startsOn')}>{day(terms.startsOn)}</MetadataListItem>
        <MetadataListItem label={t('workPage.endsOn')}>{terms.endsOn ? day(terms.endsOn) : '–'}</MetadataListItem>
        <MetadataListItem label={t('maintenance.months')}>{monthNames.join(', ') || t('maintenance.everyMonth')}</MetadataListItem>
        <MetadataListItem label={t('maintenance.skippedDays')}>{terms.skippedDays.map(day).join(', ') || '–'}</MetadataListItem>
      </MetadataList>
    </SettingsGroup>
  );
}

function Points({ route: { program: { terms, labels } } }: { route: RouteDetails }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('patrolRoutes.points')}</Heading>
      <List aria-label={t('patrolRoutes.points')} hasDividers>
        {labels.map(({ path, procedureTitle, assigneeName }, index) => {
          const hint = terms.checkpoints[index]?.hint;
          return (
            // A route can pass the same place twice, so only the position tells them apart.
            <ListItem
              key={`${index}`}
              label={<Text>{`${index + 1}. ${placeName(path)}`}</Text>}
              description={(
                <VStack gap={0}>
                  <Text type="supporting">{[procedureTitle, assigneeName].filter(Boolean).join(' · ')}</Text>
                  {hint && <Text type="supporting" style={WRITTEN}>{hint}</Text>}
                </VStack>
              )}
            />
          );
        })}
      </List>
    </VStack>
  );
}

/** One route: when its patrols come, and which points they visit in which order. */
export default function RoutePage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = usePatrolRoute(id);
  return (
    <Page
      title={data?.program.item.name ?? t('patrolRoutes.one')}
      actions={(
        <>
          {data?.program.canChange && <Button label={t('patrolRoutes.edit')} href={editPatrolRouteAddress(id)} />}
          <Link href={PATROL_ROUTES_ADDRESS}>{t('patrolRoutes.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <DetailColumns rest={<Terms route={data} />}>
          {data.program.canStart && <StartPatrol key={id} id={id} />}
          <Link href={patrolsOf(id)}>{t('patrolRoutes.patrols')}</Link>
          <Points route={data} />
        </DetailColumns>
      )}
    </Page>
  );
}

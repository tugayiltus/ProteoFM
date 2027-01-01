import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { oneOf } from '../assets/assets';
import { addDays, firstOfWeek } from '../maintenance/days';
import { todayIn } from '../maintenance/maintenance';
import { SiteFilter } from '../reports/SiteFilter';
import { periodOf } from '../reports/period';
import { useAllTeams } from '../teams/teams';
import { HistoryTable } from './HistoryTable';
import { COUNTED, GROUPINGS, useInspectionHistory } from './history';

const SITE_RIGHTS = ['ViewReports'] as const;
/** Without a choice the page shows this week and the seven before it. */
const DAYS_BACK = 49;

/** How the inspections of each week went, by site, team or program. */
export default function InspectionHistoryPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { dateTime } = useDates();
  const [today] = useState(() => todayIn(account.organization.timeZone));
  const chosen = periodOf(address.text);
  const to = chosen.to ?? today;
  const from = chosen.from ?? addDays(firstOfWeek(to, 'Monday'), -DAYS_BACK);
  const by = oneOf(GROUPINGS, address.text('by')) ?? 'Facility';
  const counted = oneOf(COUNTED, address.text('count')) ?? 'rounds';
  const team = address.id('team');
  const program = address.id('program');
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data, error } = useInspectionHistory({ from, to, by, site: address.id('site'), team, program });
  // Only a history by program names the program.
  const programName = data?.by === 'Program' ? data.groups.find(({ id }) => id === program)?.name : undefined;
  return (
    <Page title={t('inspectionHistory.title')}>
      <VStack gap={6}>
        <HStack gap={3} wrap="wrap" vAlign="end">
          <DayInput label={t('period.from')} input={{ value: from, onChange: (day) => address.change('from', day || null), isRequired: false }} />
          <DayInput label={t('period.to')} input={{ value: to, onChange: (day) => address.change('to', day || null), isRequired: false }} />
          <Selector
            label={t('inspectionHistory.groupBy')}
            value={by}
            options={GROUPINGS.map((value) => ({ value, label: t(`inspectionHistory.by.${value}`) }))}
            onChange={(value) => address.change('by', value)}
          />
          <Selector
            label={t('inspectionHistory.counted')}
            value={counted}
            options={COUNTED.map((value) => ({ value, label: t(`inspectionHistory.${value}`) }))}
            onChange={(value) => address.change('count', value)}
          />
          <SiteFilter address={address} rights={SITE_RIGHTS} />
          {canSeeTeams && (
            <Selector
              label={t('approvals.team')}
              value={team}
              placeholder={t('workOrders.anyTeam')}
              options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
              onChange={(value) => address.change('team', value)}
              hasClear
              hasSearch
            />
          )}
          {program && (
            <Token
              label={programName ? t('inspectionPrograms.chosen', { name: programName }) : t('inspectionPrograms.one')}
              onRemove={() => address.change('program', null)}
            />
          )}
        </HStack>
        <ProblemBanner error={error ?? teamsError} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data && !error && data.groups.length === 0 && <EmptyState title={t('inspectionHistory.none')} />}
        {data && !error && data.groups.length > 0 && (
          <VStack gap={2}>
            <HistoryTable history={data} counted={counted} />
            <Text type="supporting" color="secondary">{t('inspectionHistory.asOf', { time: dateTime(data.asOf) })}</Text>
            <Text type="supporting" color="secondary">{t('inspectionHistory.help')}</Text>
          </VStack>
        )}
      </VStack>
    </Page>
  );
}

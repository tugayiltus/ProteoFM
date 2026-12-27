import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { addDays, firstOfWeek } from '../maintenance/days';
import { todayIn } from '../maintenance/maintenance';
import { SiteFilter } from '../reports/SiteFilter';
import { possibleDay } from '../reports/period';
import { ReportTable } from './ReportTable';
import { useCleaningReport } from './report';

const SITE_RIGHTS = ['ViewReports'] as const;
/** Without a choice the page shows this week and the seven before it. Like in the other reports, weeks begin on Monday. */
const DAYS_BACK = 49;

/** What was planned, cleaned and cleaned again in each zone and shift. */
export default function ReportPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [today] = useState(() => todayIn(account.organization.timeZone));
  const to = possibleDay(address.text('to')) ?? today;
  const from = possibleDay(address.text('from')) ?? addDays(firstOfWeek(to, 'Monday'), -DAYS_BACK);
  // Both days stay as they were chosen, so that the person sees which one to correct.
  const isReversed = from > to;
  const { data, error } = useCleaningReport({ from, to, site: address.id('site') });
  const rows = isReversed || error ? undefined : data;
  return (
    <Page title={t('cleaningReport.title')}>
      <VStack gap={6}>
        <HStack gap={3} wrap="wrap" vAlign="end">
          <DayInput label={t('period.from')} input={{ value: from, onChange: (day) => address.change('from', day || null), isRequired: false }} />
          <DayInput
            label={t('period.to')}
            input={{
              value: to, onChange: (day) => address.change('to', day || null), isRequired: false,
              status: isReversed ? { type: 'error', message: t('cleaningReport.reversed') } : undefined,
            }}
          />
          <SiteFilter address={address} rights={SITE_RIGHTS} />
        </HStack>
        {!isReversed && <ProblemBanner error={error} />}
        {!rows && !error && !isReversed && <Spinner label={t('common.loading')} />}
        {rows?.length === 0 && <EmptyState title={t('cleaningReport.none')} />}
        {rows && rows.length > 0 && (
          <VStack gap={2}>
            <ReportTable rows={rows} />
            <Text type="supporting" color="secondary">{t('cleaningReport.help')}</Text>
          </VStack>
        )}
      </VStack>
    </Page>
  );
}

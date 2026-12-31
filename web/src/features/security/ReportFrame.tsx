import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { Permission } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { DayInput } from '../assets/DayInput';
import { SiteFilter } from '../reports/SiteFilter';
import type { ReportPeriod } from './reports';

interface Props {
  title: string;
  help: string;
  none: string;
  period: ReportPeriod;
  rights: readonly Permission[];
  data: readonly unknown[] | undefined;
  error: Error | null;
  /** The table. It is shown only when there are rows. */
  children: ReactNode;
}

/** A report of a period, with its days and its site. */
export function ReportFrame({ title, help, none, period: { address, from, to, isReversed }, rights, data, error, children }: Props) {
  const { t } = useTranslation();
  const rows = isReversed || error ? undefined : data;
  return (
    <Page title={title}>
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
          <SiteFilter address={address} rights={rights} />
        </HStack>
        {!isReversed && <ProblemBanner error={error} />}
        {!rows && !error && !isReversed && <Spinner label={t('common.loading')} />}
        {rows?.length === 0 && <EmptyState title={none} headingLevel={2} />}
        {rows && rows.length > 0 && (
          <VStack gap={2}>
            {children}
            <Text type="supporting" color="secondary">{help}</Text>
          </VStack>
        )}
      </VStack>
    </Page>
  );
}

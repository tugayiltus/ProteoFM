import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import { DaysFilter } from './DaysFilter';
import { daysOf } from './days';
import { useRiskReview, type RiskReviewResult } from './health';

const NAME_WIDTH = 220;
const COUNT_WIDTH = 90;
/** What went wrong stands first, because that is what the check is for. */
const COUNTS = [
  'falseAlarms', 'missedFailures', 'hits', 'undecided', 'failures', 'foundFailures', 'failuresWithoutData', 'checks', 'checksWithoutData',
] as const satisfies readonly (keyof RiskReviewResult)[];

function Result({ result }: { result: RiskReviewResult }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const title = t(`risks.kind${result.kind}`);
  const rows = COUNTS.map((name) => ({ id: name, name: t(`health.${name}`), number: count(result[name]) }));
  return (
    <VStack gap={3}>
      <Heading level={4} accessibilityLevel={3}>{title}</Heading>
      <Text type="supporting" color="secondary">{t('risks.nextDays', { count: result.horizonDays })}</Text>
      {!result.isSampleSufficient && <Banner status="warning" container="card" title={t('health.smallSample')} />}
      <Table<(typeof rows)[number] & Record<string, unknown>>
        aria-label={`${t('health.check')}: ${title}`}
        data={rows}
        idKey="id"
        columns={[
          { key: 'name', header: t('health.finding'), width: proportional(2, { minWidth: NAME_WIDTH }) },
          { key: 'number', header: t('health.count'), align: 'end', width: proportional(1, { minWidth: COUNT_WIDTH }) },
        ]}
      />
    </VStack>
  );
}

/** How often the method was wrong in the past: its false alarms and the failures that it missed. */
export function RiskReview({ assetId }: { assetId: string }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const address = useAddressFilter();
  const { data, error } = useRiskReview(assetId, daysOf(address));
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2}>{t('health.check')}</Heading>
      <Text color="secondary">{t('health.checkHelp')}</Text>
      <HStack gap={3} vAlign="end" wrap="wrap"><DaysFilter address={address} /></HStack>
      <ProblemBanner error={error} texts={{ 'validation.failed': t('health.badPeriod') }} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !error && (
        <>
          <Text>{t('health.checkSpan', { from: day(data.from), to: day(data.to) })}</Text>
          {data.results.map((result) => <Result key={result.kind} result={result} />)}
        </>
      )}
    </VStack>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { AssetPicker } from '../assets/RecordPicker';
import { ExplainLink } from '../insights/ExplainLink';
import { InsightNotes } from '../insights/InsightNotes';
import { ViewLinks } from '../operationViews/ViewLinks';
import { SiteFilter } from '../reports/SiteFilter';
import { periodAddress, periodOf, withDay } from '../reports/period';
import { usePeriodText } from '../reports/usePeriodText';
import { useAllTeams } from '../teams/teams';
import { ReportRecords, ReportResultView } from './ReportResultView';
import { CATALOGUE_ADDRESS, useCatalogue, type ReportItem } from './catalogue';
import { dimensionOf, REPORT_FORMATS, questionOf, useReportFile, useReportResult } from './result';
import { useChosenAsset } from './useChosenAsset';

const REPORT_RIGHTS = ['ViewReports'] as const;

/** Only what the report offers. The choice stands in the address, so a link opens the same result. */
function Filters({ report, address }: { report: ReportItem; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { facilityId: site, teamId, assetId } = questionOf(address, report);
  const canSeeTeams = report.hasTeam && isAllowedSomewhere(account, 'ViewTeams');
  const canSeeAssets = report.hasAsset && isAllowedSomewhere(account, 'ViewAssets');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const asset = useChosenAsset(canSeeAssets ? assetId : null);
  const period = periodOf(address.text);
  const day = (name: 'from' | 'to') => ({
    value: period[name] ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay(period, name, next || null))),
    isRequired: false,
  });
  // An asset belongs to one site, so another site needs another asset.
  const siteAddress = { ...address, change: (name: string, value: string | null) => address.changeAll({ [name]: value, asset: null }) };
  return (
    <VStack gap={2}>
      <ProblemBanner error={teamsError} />
      <HStack gap={3} wrap="wrap" vAlign="end">
        {report.time !== 'Now' && (
          <>
            <DayInput label={t('period.from')} input={day('from')} />
            <DayInput label={t('period.to')} input={day('to')} />
          </>
        )}
        <SiteFilter address={siteAddress} rights={REPORT_RIGHTS} />
        {canSeeTeams && (
          <Selector
            label={t('approvals.team')}
            value={teamId}
            placeholder={t('workOrders.anyTeam')}
            options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
            onChange={(value) => address.change('team', value)}
            hasClear
            hasSearch
          />
        )}
        {canSeeAssets && site && (
          <AssetPicker
            label={t('requests.asset')}
            placeholder={t('reportResult.anyAsset')}
            site={site}
            value={asset}
            onChange={(next) => address.choose('asset', next?.id ?? null)}
            status={undefined}
          />
        )}
        <Selector
          label={t('reportResult.groupBy')}
          value={dimensionOf(address, report)}
          placeholder={t('reportResult.noGroups')}
          options={report.dimensions.map((value) => ({ value, label: t(`reportResult.dimension.${value}`) }))}
          onChange={(value) => address.change('dimension', value)}
          hasClear
        />
      </HStack>
      <Text type="supporting" color="secondary">
        {[
          report.time === 'Now' ? t('reportResult.now') : t('reportResult.longest', { count: report.longestRange }),
          report.looksAhead && t('reportResult.ahead'),
          canSeeAssets && !site && t('reportResult.siteFirst'),
        ].filter(Boolean).join(' ')}
      </Text>
    </VStack>
  );
}

function Result({ report }: { report: ReportItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const periodText = usePeriodText();
  const address = useAddressFilter();
  const filter = questionOf(address, report);
  const dimension = dimensionOf(address, report);
  const { data, error } = useReportResult(report.id, filter, dimension, address.page);
  const file = useReportFile(report.id, filter);
  const period = data && periodText({ today: false, from: data.from ?? null, to: data.to ?? null });
  return (
    <VStack gap={6}>
      <Text>{report.description}</Text>
      <Filters report={report} address={address} />
      <ViewLinks address={address} report={report.id} />
      <HStack gap={2} wrap="wrap">
        {REPORT_FORMATS.map((format) => (
          <Button
            key={format}
            label={t(`reportResult.export.${format}`)}
            onClick={() => file.mutate(format)}
            isLoading={file.isPending && file.variables === format}
            isDisabled={file.isPending || !data}
          />
        ))}
        <ExplainLink subject={{ reportId: report.id, ...filter }} isAllowed />
      </HStack>
      <ProblemBanner error={file.error} />
      {file.data && <Done text={t('reports.saved', { name: file.data })} />}
      {data && (
        <Text type="supporting" color="secondary">
          {[period && `${period}.`, t('reports.asOf', { time: dateTime(data.readAt) })].filter(Boolean).join(' ')}
        </Text>
      )}
      {data && <ReportResultView report={report} dimension={dimension} result={data} />}
      <InsightNotes source={{ reportId: report.id }} />
      {data && <Heading level={3} accessibilityLevel={2}>{t('reportResult.records')}</Heading>}
      <ListFrame address={address} none={t('reportResult.noRecords')} error={error} data={data?.rows}>
        {data && <ReportRecords report={report} rows={data.rows.items} />}
      </ListFrame>
    </VStack>
  );
}

/** One report of the catalogue with its filters, its figures and the records behind them. */
export default function ReportResultPage() {
  const { t } = useTranslation();
  const { reportId = '' } = useParams();
  const { data: reports, error } = useCatalogue();
  const report = reports?.find(({ id }) => id === reportId);
  const back = <Link href={CATALOGUE_ADDRESS}>{t('reportCatalogue.title')}</Link>;
  return (
    <Page title={report?.name ?? t('reportResult.report')} actions={back}>
      <ProblemBanner error={error} />
      {!reports && !error && <Spinner label={t('common.loading')} />}
      {reports && !report && <EmptyState title={t('reportResult.unknown')} headingLevel={2} />}
      {report?.obstacle && (
        <EmptyState title={t(`reportCatalogue.obstacle.${report.obstacle}`)} description={report.description} headingLevel={2} />
      )}
      {report && !report.obstacle && <Result key={report.id} report={report} />}
    </Page>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { DayInput } from '../assets/DayInput';
import { useCatalogue, type ReportItem } from '../reportCatalogue/catalogue';
import { questionOf, resultAddress } from '../reportCatalogue/result';
import { SiteFilter } from '../reports/SiteFilter';
import { periodAddress, periodOf, withDay } from '../reports/period';
import { usePeriodText } from '../reports/usePeriodText';
import { CardFigures } from './CardFigures';
import { CardFrame, CardGrid } from './CardFrame';
import {
  DASHBOARDS_ADDRESS, editDashboardAddress, isClosed, useCard, useDashboard, useForgetCards, useRefreshDashboards, useRemoveDashboard, type DashboardCardItem, type DashboardItem,
} from './dashboards';

const REPORT_RIGHTS = ['ViewReports'] as const;

type Address = ReturnType<typeof useAddressFilter>;

/** A card that the person can read. */
function OpenCard({ dashboardId, item: { card, reportName }, report, address }: {
  dashboardId: string; item: DashboardCardItem; report: ReportItem; address: Address;
}) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const periodText = usePeriodText();
  const { data, error } = useCard(dashboardId, card, questionOf(address, report));
  const name = card.title ?? reportName;
  if (data === null) {
    return <CardFrame name={name} color="Neutral"><Text>{t('dashboards.closed')}</Text></CardFrame>;
  }

  const period = data && periodText({ today: false, from: data.result.from ?? null, to: data.result.to ?? null });
  return (
    <CardFrame name={name} color={card.color} href={data && resultAddress(card.reportId, data.filter, card.dimension)}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <CardFigures card={card} report={report} answer={data} name={name} />}
      {data && (
        <Text type="supporting" color="secondary">
          {[period && `${period}.`, t('reports.asOf', { time: dateTime(data.result.readAt) })].filter(Boolean).join(' ')}
        </Text>
      )}
    </CardFrame>
  );
}

function Cards({ dashboard, reports }: { dashboard: DashboardItem; reports: readonly ReportItem[] }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const period = periodOf(address.text);
  const day = (name: 'from' | 'to') => ({
    value: period[name] ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay(period, name, next || null))),
    isRequired: false,
  });
  const contentOf = (item: DashboardCardItem) => {
    const report = reports.find(({ id }) => id === item.card.reportId);
    return item.obstacle || !report
      ? (
        <CardFrame name={item.card.title ?? item.reportName} color="Neutral">
          <Text>{t(`reportCatalogue.obstacle.${item.obstacle ?? 'NotKept'}`)}</Text>
        </CardFrame>
      )
      : <OpenCard dashboardId={dashboard.id} item={item} report={report} address={address} />;
  };
  if (dashboard.cards.length === 0) {
    return <EmptyState title={t('dashboards.noCards')} headingLevel={2} />;
  }

  return (
    <VStack gap={6}>
      <VStack gap={2}>
        <HStack gap={3} wrap="wrap" vAlign="end">
          <DayInput label={t('period.from')} input={day('from')} />
          <DayInput label={t('period.to')} input={day('to')} />
          <SiteFilter address={address} rights={REPORT_RIGHTS} />
        </HStack>
        <Text type="supporting" color="secondary">{t('dashboards.filterHelp')}</Text>
      </VStack>
      <CardGrid cards={dashboard.cards.map((item) => ({ key: item.card.id, size: item.card.size, content: contentOf(item) }))} />
    </VStack>
  );
}

function OwnActions({ dashboard }: { dashboard: DashboardItem }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefreshDashboards();
  const removal = useRemoveDashboard(dashboard);
  return (
    <ConfirmButton
      label={t('dashboards.delete')}
      question={t('dashboards.deleteQuestion', { name: dashboard.name })}
      onConfirm={async () => {
        await removal.mutateAsync();
        await navigate(DASHBOARDS_ADDRESS, { replace: true });
        await refresh();
      }}
    />
  );
}

/** One dashboard with the figures of its cards, each with the rights of the reader. */
export default function DashboardPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useDashboard(id);
  const catalogue = useCatalogue();
  const hasEnded = isClosed(error);
  const dashboard = hasEnded ? undefined : data;
  const problem = error ?? catalogue.error;
  // The cards are not on the page any more, so their figures must not wait in the memory either.
  const forget = useForgetCards(id);
  const forgetCards = useRef(forget);
  useEffect(() => {
    forgetCards.current = forget;
  });
  useEffect(() => {
    if (hasEnded) {
      forgetCards.current();
    }
  }, [hasEnded]);
  return (
    <Page
      title={dashboard?.name ?? t('dashboards.one')}
      actions={(
        <>
          {dashboard?.isOwn && <Button label={t('dashboards.edit')} href={editDashboardAddress(dashboard.id)} />}
          {dashboard?.isOwn && <OwnActions dashboard={dashboard} />}
          <Link href={DASHBOARDS_ADDRESS}>{t('dashboards.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={problem} />
      {!(dashboard && catalogue.data) && !problem && <Spinner label={t('common.loading')} />}
      {dashboard && catalogue.data && <Cards dashboard={dashboard} reports={catalogue.data} />}
    </Page>
  );
}

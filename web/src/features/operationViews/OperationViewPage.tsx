import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { DemandByHour } from './DemandByHour';
import { OperationFile } from './OperationFile';
import { OperationFilters } from './OperationFilters';
import { OperationPivot } from './OperationPivot';
import { OperationProblem } from './OperationProblem';
import { OperationTable, OperationTotals } from './OperationTable';
import { StateStrips } from './StateStrips';
import { TimeHelp } from './TimeHelp';
import { ViewHelp } from './ViewHelp';
import { WorkSteps } from './WorkSteps';
import { questionOf } from './filter';
import { knownView, OPERATIONS_ADDRESS, useOperationView, useOperationViews, type OperationViewItem } from './operationViews';
import { useSpanText } from './useSpanText';
import { leftOut, originOf } from './ways';

function Result({ view }: { view: OperationViewItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const spanText = useSpanText();
  const address = useAddressFilter();
  const question = questionOf(address, view);
  const { data, error } = useOperationView(view.id, question, address.page);
  const known = knownView(view.id);
  const lost = leftOut(t, address.text);
  return (
    <VStack gap={6}>
      {known && <Text>{t(`operationViews.help.${known}`)}</Text>}
      <OperationFilters view={view} address={address} error={error} />
      {lost.length > 0 && <Banner status="info" container="card" title={t('operationViews.leftOut', { filters: lost.join(', ') })} />}
      <OperationProblem error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <Text type="supporting" color="secondary">{`${spanText(data) ?? ''}. ${t('reports.asOf', { time: dateTime(data.asOf) })}`}</Text>
      )}
      {data?.hidesPersons && <Banner status="info" container="card" title={t('operationViews.hidesPersons')} />}
      <OperationFile id={view.id} question={question} isReady={data !== undefined} />
      {view.columns.some(({ id }) => id === 'ElapsedMinutes') && <TimeHelp />}
      {data && <ViewHelp view={data} />}
      {data && <OperationTotals view={data} address={address} />}
      {data?.id === 'V01' && data.rows.items.length > 0 && <DemandByHour view={data} />}
      {data?.id === 'V05' && data.rows.items.length > 0 && <StateStrips view={data} />}
      {data?.pivot && data.rows.items.length > 0 && <OperationPivot view={data} pivot={data.pivot} address={address} />}
      {data && (
        <WorkSteps>
          {(choose) => (
            <ListFrame address={address} none={t('operationViews.none')} error={null} data={data.rows}>
              <OperationTable name={known ? t(`operationViews.name.${known}`) : view.id} view={data} address={address} onStep={choose} />
            </ListFrame>
          )}
        </WorkSteps>
      )}
    </VStack>
  );
}

/** One operation view: its filter, its numbers as chart and as table, and the way to the works behind them. */
export default function OperationViewPage() {
  const { t } = useTranslation();
  const { viewId = '' } = useParams();
  const origin = originOf(t, useAddressFilter().text);
  const { data: views, error } = useOperationViews();
  const view = views?.find(({ id }) => id === viewId);
  const known = view && knownView(view.id);
  return (
    <Page
      title={known ? t(`operationViews.name.${known}`) : view?.id ?? t('operationViews.view')}
      actions={(
        <>
          {origin && <Button label={t('operationViews.backTo', { page: origin.name })} href={origin.href} />}
          <Button label={t('operationViews.title')} href={OPERATIONS_ADDRESS} />
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!views && !error && <Spinner label={t('common.loading')} />}
      {views && !view && <EmptyState title={t('operationViews.unknown')} headingLevel={2} />}
      {view?.obstacle && <EmptyState title={t(`reportCatalogue.obstacle.${view.obstacle}`)} headingLevel={2} />}
      {view && !view.obstacle && <Result key={view.id} view={view} />}
    </Page>
  );
}

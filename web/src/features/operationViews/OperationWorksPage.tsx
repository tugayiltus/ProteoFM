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
import { OperationProblem } from './OperationProblem';
import { OperationWorksTable } from './OperationWorksTable';
import { WorkSteps } from './WorkSteps';
import { questionOf, type Address } from './filter';
import {
  knownView, useOperationViews, useOperationWorks, viewAddress, type OperationColumn, type OperationViewItem,
} from './operationViews';
import { useSpanText } from './useSpanText';

interface Props { view: OperationViewItem; figure: OperationColumn['id']; name: string; address: Address }

function Works({ view, figure, name, address }: Props) {
  const { t } = useTranslation();
  const spanText = useSpanText();
  const question = questionOf(address, view);
  const row = address.text('row');
  const { data, error } = useOperationWorks(view.id, { question, figure, row }, address.page);
  const span = spanText(question);
  return (
    <VStack gap={6}>
      <VStack gap={1}>
        {data && <Text type="display-3">{t('operationViews.count', { count: data.total })}</Text>}
        <Text>{t(row ? 'operationViews.ofRow' : 'operationViews.ofTotals')}</Text>
        {span && <Text type="supporting" color="secondary">{span}</Text>}
      </VStack>
      <OperationProblem error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <WorkSteps>
          {(choose) => (
            <ListFrame address={address} none={t('operationViews.none')} error={null} data={data}>
              <OperationWorksTable name={name} works={data.items} onStep={choose} />
            </ListFrame>
          )}
        </WorkSteps>
      )}
    </VStack>
  );
}

/** The works behind one count of an operation view, with the filter that the view had. */
export default function OperationWorksPage() {
  const { t } = useTranslation();
  const { viewId = '' } = useParams();
  const address = useAddressFilter();
  const { data: views, error } = useOperationViews();
  const view = views?.find(({ id, obstacle }) => id === viewId && !obstacle);
  const figure = view?.columns.find(({ id, opensWorks }) => opensWorks && id === address.text('figure'))?.id;
  const known = view && knownView(view.id);
  const viewName = known ? t(`operationViews.name.${known}`) : view?.id ?? t('operationViews.view');
  const name = figure ? `${viewName}: ${t(`operationViews.column.${figure}`)}` : viewName;
  const back = address.carryTo(viewAddress(viewId), { figure: null, row: null, viewPage: null, page: address.text('viewPage') });
  return (
    <Page title={name} actions={<Button label={t('operationViews.back')} href={back} />}>
      <ProblemBanner error={error} />
      {!views && !error && <Spinner label={t('common.loading')} />}
      {views && !(view && figure) && <EmptyState title={t('operationViews.noList')} headingLevel={2} />}
      {view && figure && <Works view={view} figure={figure} name={name} address={address} />}
    </Page>
  );
}

import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Details } from '../workOrders/WorkOrderPage';
import { MY_JOBS_ADDRESS } from '../workOrders/fulfilment';
import { useWorkOrder, workOrderAddress } from '../workOrders/workOrders';
import { JobActions } from './JobActions';

/**
 * One piece of work for the technician who does it, made for a phone: first what to do now, then the facts.
 * Every part stays when the work goes to somebody else, because it explains why the last change was refused.
 */
export default function MyJobPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useWorkOrder(id);
  return (
    <Page title={data?.title ?? t('fieldWork.title')} actions={<Link href={MY_JOBS_ADDRESS}>{t('fieldWork.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <JobActions workOrder={data} isCurrent={!error} />}
      {data && !data.canWork && (
        <Banner
          status="info"
          container="card"
          title={t('fieldWork.notYours')}
          endContent={<Button label={t('fieldWork.openWorkOrder')} href={workOrderAddress(id)} />}
        />
      )}
      {data && <Details workOrder={data} />}
    </Page>
  );
}

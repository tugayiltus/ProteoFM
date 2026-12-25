import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { assetEntry, placeName } from '../assets/assets';
import { myJobAddress, useMyJobs } from '../workOrders/fulfilment';
import { STATUS_COLORS, type WorkOrderItem } from '../workOrders/workOrders';

function Job({ job, readAt }: { job: WorkOrderItem; readAt: number }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { id, number, title, status, priority, place, asset, dueAt, timeZone } = job;
  // Submitted work waits for the reviewer, so the technician is no longer late with it.
  const isOverdue = dueAt !== null && status !== 'PendingReview' && Date.parse(dueAt) < readAt;
  return (
    <ListItem
      href={myJobAddress(id)}
      label={title}
      description={(
        <VStack gap={1}>
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Badge variant={STATUS_COLORS[status]} label={t(`workStatus.${status}`)} />
            <Text color="secondary">{`${t('requestCategories.priority')}: ${t(`priority.${priority}`)}`}</Text>
            <Text color="secondary">{number}</Text>
          </HStack>
          <Text color="secondary">{placeName(place)}</Text>
          {asset && <Text color="secondary">{assetEntry(asset).label}</Text>}
          {dueAt && <Text color="secondary">{t(isOverdue ? 'fieldWork.overdue' : 'fieldWork.due', { date: dateTimeIn(timeZone, dueAt) })}</Text>}
        </VStack>
      )}
    />
  );
}

/** The unfinished work of a technician, the most urgent first. */
export default function MyJobsPage() {
  const { t } = useTranslation();
  const { data, error, dataUpdatedAt } = useMyJobs();
  return (
    <Page title={t('fieldWork.title')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('fieldWork.none')} />}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('fieldWork.title')}>
          {data.map((job) => <Job key={job.id} job={job} readAt={dataUpdatedAt} />)}
        </List>
      )}
    </Page>
  );
}

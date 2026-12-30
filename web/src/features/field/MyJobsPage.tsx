import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { CalendarIcon, ChatBubbleLeftEllipsisIcon, ChatBubbleLeftRightIcon, QrCodeIcon } from '@heroicons/react/24/outline';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { navigationFor } from '../../shell/navigation';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, placeName } from '../assets/assets';
import { SCAN_ADDRESS } from '../labels/labels';
import { MESSAGES_ADDRESS } from '../messages/messages';
import { myJobAddress, useMyJobs } from '../workOrders/fulfilment';
import { useStatusName } from '../workOrders/useStatusName';
import { STATUS_COLORS, type WorkOrderItem } from '../workOrders/workOrders';

function Job({ job }: { job: WorkOrderItem & { isOverdue: boolean } }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const { id, number, title, status, priority, place, asset, dueAt, timeZone, isOverdue, isSample } = job;
  return (
    <ListItem
      href={myJobAddress(id)}
      label={title}
      description={(
        <VStack gap={1}>
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
            {isSample && <SampleMark />}
            <Text color="secondary">{`${t('requestCategories.priority')}: ${t(`priority.${priority}`)}`}</Text>
            <Text color="secondary">{number}</Text>
          </HStack>
          <Text color="secondary">{placeName(place)}</Text>
          {asset && <Text color="secondary">{assetEntry(t, asset).label}</Text>}
          {dueAt && <Text color="secondary">{t(isOverdue ? 'fieldWork.overdue' : 'fieldWork.due', { date: dateTimeIn(timeZone, dueAt) })}</Text>}
        </VStack>
      )}
    />
  );
}

/** What a technician starts from here, by the entry of the menu that it needs. */
const QUICK = [
  { needs: SCAN_ADDRESS, href: SCAN_ADDRESS, text: 'scan', icon: QrCodeIcon },
  { needs: '/portal/requests', href: '/portal/requests/new', text: 'request', icon: ChatBubbleLeftEllipsisIcon },
  { needs: MESSAGES_ADDRESS, href: MESSAGES_ADDRESS, text: 'messages', icon: ChatBubbleLeftRightIcon },
  { needs: '/work-schedule', href: '/work-schedule', text: 'schedule', icon: CalendarIcon },
] as const;

function QuickMenu() {
  const { t } = useTranslation();
  const own = navigationFor(useSignedIn()).flatMap(({ items }) => items.map(({ href }) => href));
  const entries = QUICK.filter(({ needs }) => own.includes(needs));
  return entries.length > 0 && (
    <HStack gap={2} wrap="wrap" role="group" aria-label={t('fieldWork.quick.title')}>
      {entries.map(({ href, text, icon }) => (
        <Button key={href} href={href} size="lg" label={t(`fieldWork.quick.${text}`)} icon={<Icon icon={icon} size="sm" />} />
      ))}
    </HStack>
  );
}

/** The unfinished work of a technician, the most urgent first. */
export default function MyJobsPage() {
  const { t } = useTranslation();
  const { data, error } = useMyJobs();
  return (
    <Page title={t('fieldWork.title')}>
      <QuickMenu />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('fieldWork.none')} />}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('fieldWork.title')}>
          {data.map((job) => <Job key={job.id} job={job} />)}
        </List>
      )}
    </Page>
  );
}

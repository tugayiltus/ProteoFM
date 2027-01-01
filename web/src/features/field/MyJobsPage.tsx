import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { CalendarIcon, ChatBubbleLeftEllipsisIcon, ChatBubbleLeftRightIcon, QrCodeIcon } from '@heroicons/react/24/outline';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { navigationFor } from '../../shell/navigation';
import { useSignedIn } from '../../shell/useSignedIn';
import { SCAN_ADDRESS } from '../labels/labels';
import { MESSAGES_ADDRESS } from '../messages/messages';
import { useMyJobs } from '../workOrders/fulfilment';
import { JobGroups } from './JobGroups';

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
      {data && data.length > 0 && <JobGroups jobs={data} />}
    </Page>
  );
}

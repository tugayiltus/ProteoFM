import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { JobGroups } from '../field/JobGroups';
import { SetupTour } from '../onboarding/SetupTour';
import { newRequestAddress } from '../requests/requests';
import { WorkFigures } from '../workOrders/WorkFigures';
import { jobGroups, MY_JOBS_ADDRESS, useMyJobs } from '../workOrders/fulfilment';
import { CriticalAssets } from './CriticalAssets';

/** What of the own work cannot wait. */
function OwnWork() {
  const { t } = useTranslation();
  const { data, error } = useMyJobs();
  const isFree = data !== undefined && Object.entries(jobGroups(data)).every(([name, jobs]) => name === 'other' || jobs.length === 0);
  return (
    <VStack gap={3}>
      <HStack gap={2} hAlign="between" vAlign="center" wrap="wrap">
        <Heading level={3} accessibilityLevel={2}>{t('fieldWork.title')}</Heading>
        <Link href={MY_JOBS_ADDRESS}>{t('fieldWork.all')}</Link>
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {isFree && <Text color="secondary">{t(data.length === 0 ? 'fieldWork.none' : 'home.nothingUrgent')}</Text>}
      {data && !isFree && <JobGroups jobs={data} level={3} isShort />}
    </VStack>
  );
}

/** The first page: the work that needs somebody now, then the ways to everything else. */
export default function HomePage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canRequest = isAllowedSomewhere(account, 'CreateRequests');
  const hasWork = isAllowedSomewhere(account, 'ViewWorkOrders');
  const plans = isAllowedSomewhere(account, 'ManageWorkOrders');
  const seesAssets = isAllowedSomewhere(account, 'ViewAssets');
  const lists = (
    <>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('home.tasks')}</Heading>
        <List aria-label={t('home.tasks')} hasDividers>
          {canRequest && <ListItem label={t('requests.new')} description={<Text type="supporting">{t('home.newRequestHint')}</Text>} href={newRequestAddress()} />}
          {canRequest && <ListItem label={t('nav.requests')} description={<Text type="supporting">{t('home.requestsHint')}</Text>} href="/portal/requests" />}
          {hasWork && (
            <ListItem label={t('nav.myJobs')} description={<Text type="supporting">{t('home.myJobsHint')}</Text>} href="/field/my-jobs" />
          )}
          {plans && (
            <ListItem label={t('nav.approvals')} description={<Text type="supporting">{t('home.approvalsHint')}</Text>} href="/operations/approvals" />
          )}
          <ListItem label={t('nav.notifications')} description={<Text type="supporting">{t('home.notificationsHint')}</Text>} href="/notifications" />
        </List>
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('home.next')}</Heading>
        <List hasDividers>
          <ListItem label={t('nav.profile')} description={<Text type="supporting">{t('home.profileHint')}</Text>} href="/profile" />
          <ListItem label={t('nav.security')} description={<Text type="supporting">{t('home.securityHint')}</Text>} href="/profile/security" />
          {isAllowed(account, 'ManageOrgSettings') && (
            <ListItem label={t('nav.organization')} description={<Text type="supporting">{t('home.organizationHint')}</Text>} href="/admin/organization" />
          )}
          {isAllowed(account, 'ManageOrgSettings') && (
            <ListItem label={t('nav.authentication')} description={<Text type="supporting">{t('home.authenticationHint')}</Text>} href="/admin/authentication" />
          )}
        </List>
      </VStack>
    </>
  );
  return (
    <Page title={t('home.title')}>
      <VStack gap={1}>
        <Heading level={2}>{t('home.welcome', { name: account.user.displayName })}</Heading>
        <Text type="body" color="secondary">{t('home.organization', { name: account.organization.name })}</Text>
      </VStack>
      {hasWork || seesAssets
        ? (
          <DetailColumns rest={lists}>
            {plans && <WorkFigures />}
            {hasWork && <OwnWork />}
            {seesAssets && <CriticalAssets />}
          </DetailColumns>
        )
        : lists}
      {isAllowed(account, 'ManageOrgSettings') && <SetupTour />}
    </Page>
  );
}

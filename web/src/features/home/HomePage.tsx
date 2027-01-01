import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { SetupTour } from '../onboarding/SetupTour';
import { newRequestAddress } from '../requests/requests';

export default function HomePage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canRequest = isAllowedSomewhere(account, 'CreateRequests');
  return (
    <Page title={t('home.title')}>
      <VStack gap={1}>
        <Heading level={2}>{t('home.welcome', { name: account.user.displayName })}</Heading>
        <Text type="body" color="secondary">{t('home.organization', { name: account.organization.name })}</Text>
      </VStack>
      {isAllowed(account, 'ManageOrgSettings') && <SetupTour />}
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('home.tasks')}</Heading>
        <List aria-label={t('home.tasks')} hasDividers>
          {canRequest && <ListItem label={t('requests.new')} description={t('home.newRequestHint')} href={newRequestAddress()} />}
          {canRequest && <ListItem label={t('nav.requests')} description={t('home.requestsHint')} href="/portal/requests" />}
          {isAllowedSomewhere(account, 'ViewWorkOrders') && (
            <ListItem label={t('nav.myJobs')} description={t('home.myJobsHint')} href="/field/my-jobs" />
          )}
          {isAllowedSomewhere(account, 'ManageWorkOrders') && (
            <ListItem label={t('nav.approvals')} description={t('home.approvalsHint')} href="/operations/approvals" />
          )}
          <ListItem label={t('nav.notifications')} description={t('home.notificationsHint')} href="/notifications" />
        </List>
      </VStack>
      <VStack gap={2}>
        <Heading level={3} accessibilityLevel={2}>{t('home.next')}</Heading>
        <List hasDividers>
          <ListItem label={t('nav.profile')} description={t('home.profileHint')} href="/profile" />
          <ListItem label={t('nav.security')} description={t('home.securityHint')} href="/profile/security" />
          {isAllowed(account, 'ManageOrgSettings') && (
            <ListItem label={t('nav.organization')} description={t('home.organizationHint')} href="/admin/organization" />
          )}
          {isAllowed(account, 'ManageOrgSettings') && (
            <ListItem label={t('nav.authentication')} description={t('home.authenticationHint')} href="/admin/authentication" />
          )}
        </List>
      </VStack>
    </Page>
  );
}

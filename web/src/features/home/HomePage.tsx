import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { SetupTour } from '../onboarding/SetupTour';

export default function HomePage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  return (
    <Page title={t('home.title')}>
      <VStack gap={1}>
        <Heading level={2}>{t('home.welcome', { name: account.user.displayName })}</Heading>
        <Text type="body" color="secondary">{t('home.organization', { name: account.organization.name })}</Text>
      </VStack>
      {isAllowed(account, 'ManageOrgSettings') && <SetupTour />}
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

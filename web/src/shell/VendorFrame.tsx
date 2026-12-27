import { AppShell } from '@astryxdesign/core/AppShell';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TopNav, TopNavHeading } from '@astryxdesign/core/TopNav';
import { useMutation } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useSession, type Account } from '../api/session';
import { LanguageMenu } from './LanguageMenu';
import { ProblemBanner } from './ProblemBanner';
import { ORGANIZATIONS, VENDOR_HOME, VENDOR_ORDERS } from './vendorAddresses';

/** The narrow frame of an outside person. It has no menu of the organization and asks the server for nothing from inside. */
export function VendorFrame({ account, languageError, children }: { account: Account; languageError: Error | null; children: ReactNode }) {
  const { t } = useTranslation();
  const { signOut } = useSession();
  const leaving = useMutation({ mutationFn: () => signOut(account) });
  return (
    <AppShell
      contentPadding={0}
      mobileNav={false}
      height="auto"
      topNav={(
        <TopNav
          label={t('portal.frame')}
          heading={<TopNavHeading heading={account.organization.name} headingHref={VENDOR_HOME} />}
          endContent={(
            <Button label={t('common.signOut')} variant="ghost" isLoading={leaving.isPending} onClick={() => leaving.mutate()} />
          )}
        />
      )}
    >
      <VStack>
        <HStack gap={4} padding={4} wrap="wrap" vAlign="center">
          <Link href={VENDOR_HOME}>{t('portal.title')}</Link>
          <Link href={VENDOR_ORDERS}>{t('portal.orders')}</Link>
          <Link href="/profile">{t('profile.title')}</Link>
          <Link href="/profile/security">{t('nav.security')}</Link>
          <Link href="/profile/data">{t('nav.personalData')}</Link>
          {account.organizations.length > 1 && <Link href={ORGANIZATIONS}>{t('nav.organizations')}</Link>}
          <LanguageMenu />
        </HStack>
        <ProblemBanner error={languageError ?? leaving.error} />
        {children}
      </VStack>
    </AppShell>
  );
}

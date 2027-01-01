import { AppShell } from '@astryxdesign/core/AppShell';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TopNav, TopNavHeading } from '@astryxdesign/core/TopNav';
import { useMutation } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { useSession, type Account } from '../api/session';
import { LanguageMenu } from './LanguageMenu';
import { ProblemBanner } from './ProblemBanner';
import { ORGANIZATIONS, VENDOR_HOME, VENDOR_ORDERS } from './vendorAddresses';

/** The narrow frame of an outside person. It has no menu of the organization and asks the server for nothing from inside. */
export function VendorFrame({ account, languageError, children }: { account: Account; languageError: Error | null; children: ReactNode }) {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const { signOut } = useSession();
  const leaving = useMutation({ mutationFn: () => signOut(account) });
  const pages = [
    { href: VENDOR_HOME, text: t('portal.title'), isCurrent: pathname.startsWith(VENDOR_HOME) },
    { href: VENDOR_ORDERS, text: t('portal.orders'), isCurrent: pathname.startsWith(VENDOR_ORDERS) },
    { href: '/profile', text: t('profile.title'), isCurrent: pathname === '/profile' },
    { href: '/profile/security', text: t('nav.security'), isCurrent: pathname === '/profile/security' },
    { href: '/profile/data', text: t('nav.personalData'), isCurrent: pathname === '/profile/data' },
    ...(account.organizations.length > 1 ? [{ href: ORGANIZATIONS, text: t('nav.organizations'), isCurrent: pathname === ORGANIZATIONS }] : []),
  ];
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
          <HStack as="nav" aria-label={t('nav.main')} gap={4} wrap="wrap" vAlign="center">
            {pages.map(({ href, text, isCurrent }) => (
              <Link key={href} href={href} weight={isCurrent ? 'bold' : 'normal'} aria-current={isCurrent ? 'page' : undefined}>{text}</Link>
            ))}
          </HStack>
          <LanguageMenu />
        </HStack>
        <ProblemBanner error={languageError ?? leaving.error} />
        {children}
      </VStack>
    </AppShell>
  );
}

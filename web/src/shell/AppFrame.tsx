import { AppShell } from '@astryxdesign/core/AppShell';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { NavIcon } from '@astryxdesign/core/NavIcon';
import { SideNav, SideNavHeading, SideNavItem, SideNavSection } from '@astryxdesign/core/SideNav';
import { VStack } from '@astryxdesign/core/Stack';
import { ArrowRightStartOnRectangleIcon, BuildingOffice2Icon } from '@heroicons/react/24/outline';
import { useMutation } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { hasTrialNotice, useEntitlement, useReadAtTrialEnd } from '../api/entitlement';
import { useSession, type Account } from '../api/session';
import { SharingSign } from '../features/locationSharing/SharingSign';
import { useSharingSender } from '../features/locationSharing/useSharingSender';
import { MESSAGES_ADDRESS } from '../features/messages/messages';
import { usePresenceSync, useUnread } from '../features/messages/usePresenceSync';
import { LanguageMenu } from './LanguageMenu';
import { OrganizationLogo } from './OrganizationLogo';
import { ProblemBanner } from './ProblemBanner';
import { TrialNotice } from './TrialNotice';
import { entryOf, navigationFor } from './navigation';

const LOGO_SIZE = 32;

/** The side navigation around every page of a signed-in person. */
export function AppFrame({ account, languageError, children }: { account: Account; languageError: Error | null; children: ReactNode }) {
  const { t } = useTranslation();
  const { pathname } = useLocation();
  const { signOut } = useSession();
  // A failure here hides only the notice. The page of the trial names it, and a refused change gives its own reason.
  const { data: entitlement } = useEntitlement(account.organization.id);
  useReadAtTrialEnd(account.organization.id, entitlement);
  usePresenceSync(account);
  useSharingSender(account.organization.id);
  const unread = useUnread(account);
  const leaving = useMutation({ mutationFn: () => signOut(account) });
  const groups = navigationFor(account, entitlement);
  const entry = entryOf(groups, pathname);
  return (
    <AppShell
      contentPadding={0}
      banner={(
        <VStack gap={0}>
          <SharingSign orgId={account.organization.id} />
          {hasTrialNotice(entitlement) && <TrialNotice entitlement={entitlement} timeZone={account.organization.timeZone} />}
        </VStack>
      )}
      sideNav={
        <SideNav
          aria-label={t('nav.main')}
          header={
            <SideNavHeading
              heading={account.organization.name}
              headingHref="/"
              icon={account.logoId
                ? <OrganizationLogo organizationId={account.organization.id} logoId={account.logoId} size={LOGO_SIZE} />
                : <NavIcon icon={<Icon icon={BuildingOffice2Icon} size="sm" />} />}
            />
          }
          topContent={<VStack gap={2}><LanguageMenu /><ProblemBanner error={languageError} /></VStack>}
          footer={
            <VStack gap={2}>
              <ProblemBanner error={leaving.error} />
              <Button
                label={t('common.signOut')}
                variant="ghost"
                icon={<Icon icon={ArrowRightStartOnRectangleIcon} size="sm" />}
                isLoading={leaving.isPending}
                onClick={() => leaving.mutate()}
              />
            </VStack>
          }
        >
          {groups.map((group) => (
            <SideNavSection key={group.title} title={t(`nav.${group.title}`)} isHeaderHidden={group.title === 'main'}>
              {group.items.map((item) => (
                <SideNavItem
                  key={item.href}
                  label={t(`nav.${item.text}`)}
                  icon={item.icon}
                  href={item.href}
                  isSelected={item.href === entry}
                  endContent={item.href === MESSAGES_ADDRESS && unread > 0 && <Badge variant="info" label={t('messages.unread', { count: unread })} />}
                />
              ))}
            </SideNavSection>
          ))}
        </SideNav>
      }
    >
      {children}
    </AppShell>
  );
}

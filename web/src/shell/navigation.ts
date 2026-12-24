import {
  Bars3Icon, BuildingOffice2Icon, HomeIcon, KeyIcon, MapPinIcon, ShieldCheckIcon, UserCircleIcon,
} from '@heroicons/react/24/outline';
import { isAllowed, isAllowedSomewhere, type Account } from '../api/session';
import type en from '../i18n/locales/en.json';

export interface NavigationItem { href: string; text: keyof typeof en.nav; icon: typeof HomeIcon }
export interface NavigationGroup { title: 'main' | 'account' | 'administration'; items: NavigationItem[] }

/** The pages that this person can open. The side navigation and the menu page show the same list. */
export function navigationFor(account: Account): NavigationGroup[] {
  const groups: NavigationGroup[] = [
    { title: 'main', items: [{ href: '/', text: 'home', icon: HomeIcon }, { href: '/menu', text: 'menu', icon: Bars3Icon }] },
    {
      title: 'account',
      items: [
        { href: '/profile', text: 'profile', icon: UserCircleIcon },
        { href: '/profile/security', text: 'security', icon: ShieldCheckIcon },
      ],
    },
  ];
  if (isAllowedSomewhere(account, 'ViewLocations')) {
    groups[0]?.items.push({ href: '/locations', text: 'locations', icon: MapPinIcon });
  }

  if (account.organizations.length > 1) {
    groups[1]?.items.push({ href: '/organizations/select', text: 'organizations', icon: BuildingOffice2Icon });
  }

  if (isAllowed(account, 'ManageOrgSettings')) {
    groups.push({ title: 'administration', items: [{ href: '/admin/authentication', text: 'authentication', icon: KeyIcon }] });
  }

  return groups;
}

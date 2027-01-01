import { Badge } from '@astryxdesign/core/Badge';
import { SideNavItem, SideNavSection } from '@astryxdesign/core/SideNav';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { MESSAGES_ADDRESS } from '../features/messages/messages';
import { entryOf, type NavigationGroup, type NavigationItem } from './navigation';

/** A menu up to this length is read at a glance, so it starts with every group open. */
const SHORT_MENU = 14;

/** The entries of the side navigation. The group of the open page is open, and a group that was opened stays open. */
export function NavigationGroups({ groups, pathname, unread }: { groups: readonly NavigationGroup[]; pathname: string; unread: number }) {
  const { t } = useTranslation();
  const entry = entryOf(groups, pathname);
  const current = groups.find(({ items }) => items.some(({ href }) => href === entry))?.title;
  const [shown, setShown] = useState(current);
  const [open, setOpen] = useState<ReadonlySet<NavigationGroup['title'] | undefined>>(() => {
    const isShort = groups.flatMap(({ items }) => items).length <= SHORT_MENU;
    return new Set(isShort ? groups.map(({ title }) => title) : [current]);
  });
  if (shown !== current) {
    setShown(current);
    setOpen(new Set([...open, current]));
  }

  const fold = (title: NavigationGroup['title'], isFolded: boolean) => {
    setOpen(new Set(isFolded ? [...open].filter((other) => other !== title) : [...open, title]));
  };
  const entryFor = ({ href, text, icon }: NavigationItem, hasIcon: boolean) => (
    <SideNavItem
      key={href}
      label={t(`nav.${text}`)}
      icon={hasIcon ? icon : undefined}
      href={href}
      isSelected={href === entry}
      endContent={href === MESSAGES_ADDRESS && unread > 0 && <Badge variant="info" label={t('messages.unread', { count: unread })} />}
    />
  );
  return (
    <SideNavSection title={t('nav.main')} isHeaderHidden>
      {groups.map(({ title, icon, items }) => (title === 'main'
        ? items.map((item) => entryFor(item, true))
        : (
          <SideNavItem
            key={title}
            label={t(`nav.${title}`)}
            icon={icon}
            collapsible={{ isCollapsed: !open.has(title), onCollapsedChange: (isFolded) => fold(title, isFolded) }}
          >
            {items.map((item) => entryFor(item, false))}
          </SideNavItem>
        )))}
    </SideNavSection>
  );
}

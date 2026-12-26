import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useEntitlement } from '../../api/entitlement';
import { Page } from '../../shell/Page';
import { navigationFor } from '../../shell/navigation';
import { useSignedIn } from '../../shell/useSignedIn';

/** Every page that the person can open, for small screens and for those who like a list. */
export default function MenuPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: entitlement } = useEntitlement(account.organization.id);
  return (
    <Page title={t('menu.title')}>
      {navigationFor(account, entitlement).map((group) => (
        <VStack key={group.title} gap={2}>
          <Heading level={3} accessibilityLevel={2}>{t(`nav.${group.title}`)}</Heading>
          <List hasDividers>
            {group.items.map((item) => (
              <ListItem
                key={item.href}
                label={t(`nav.${item.text}`)}
                href={item.href}
                startContent={<Icon icon={item.icon} size="sm" />}
              />
            ))}
          </List>
        </VStack>
      ))}
    </Page>
  );
}

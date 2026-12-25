import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ActivityTable } from '../activity/ActivityTable';
import { assetAddress } from '../assets/assets';
import type { Dashboard } from '../reports/reports';
import { useAmounts } from '../reports/useAmounts';

const inSite = (path: string, site: string | null) => (site ? `${path}?${new URLSearchParams({ site })}` : path);

/** The critical assets that do not run. They are counted now, whatever the period is. */
export function AssetSection({ critical, site }: { critical: NonNullable<Dashboard['criticalAssets']>; site: string | null }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const { total, notRunning, assets } = critical;
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('assets.criticalTitle')}</Heading>
      <Text>{total === 0 ? t('dashboard.noCritical') : t('dashboard.notRunning', { down: count(notRunning), total: count(total) })}</Text>
      {assets.length > 0 && (
        <List hasDividers aria-label={t('assets.criticalTitle')}>
          {assets.map(({ id, name, code, operatingStatus }) => (
            <ListItem key={id} label={name} description={`${code} · ${t(`assets.${operatingStatus}`)}`} href={assetAddress(id)} />
          ))}
        </List>
      )}
      {total > 0 && <Link href={inSite('/assets/critical', site)}>{t('dashboard.allCritical')}</Link>}
    </VStack>
  );
}

/** The last things that people did. */
export function ActivitySection({ items, site }: { items: Dashboard['activities']; site: string | null }) {
  const { t } = useTranslation();
  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('activity.title')}</Heading>
      {items.length === 0 ? <Text>{t('activity.none')}</Text> : <ActivityTable items={items} />}
      <Link href={inSite('/activity', site)}>{t('dashboard.allActivity')}</Link>
    </VStack>
  );
}

import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useTranslation } from 'react-i18next';
import { DELIVERIES_ADDRESS, INBOX_ADDRESS, INTEGRATIONS_ADDRESS, OPEN_REVIEWS_ADDRESS } from './integrations';

/** The ways between the pages of the integrations. Each of them has its own address, so these are links. */
export function IntegrationTabs({ current }: { current: 'connections' | 'inbox' | 'outbox' | 'reviews' }) {
  const { t } = useTranslation();
  return (
    <TabList aria-label={t('integrations.sections')} value={current} onChange={() => undefined} hasDivider>
      <Tab value="connections" label={t('integrations.connections')} href={INTEGRATIONS_ADDRESS} />
      <Tab value="inbox" label={t('integrations.inbox.title')} href={INBOX_ADDRESS} />
      <Tab value="outbox" label={t('integrations.outbox.title')} href={DELIVERIES_ADDRESS} />
      <Tab value="reviews" label={t('integrations.reviews.title')} href={OPEN_REVIEWS_ADDRESS} />
    </TabList>
  );
}

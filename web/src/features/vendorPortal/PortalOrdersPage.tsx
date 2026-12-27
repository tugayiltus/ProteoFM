import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { ORDER_COLORS } from '../purchasing/purchasing';
import { useMoney } from '../purchasing/useMoney';
import { isGone, portalOrderAddress, usePortalOrders } from './portal';

/** The orders that were sent to the vendor of this outside person, and nothing else. */
export default function PortalOrdersPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { money } = useMoney();
  const { page, change } = useAddressFilter();
  const { data, error } = usePortalOrders(page);
  const orders = isGone(error) ? undefined : data;
  return (
    <Page title={t('portal.orders')}>
      <ProblemBanner error={isGone(error) ? null : error} />
      {isGone(error) && <EmptyState title={t('portal.noAccess')} description={t('portal.noAccessHelp')} headingLevel={2} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {orders?.total === 0 && <EmptyState title={t('portal.noOrders')} description={t('portal.noOrdersHelp')} headingLevel={2} />}
      {orders && orders.items.length > 0 && (
        <List hasDividers aria-label={t('portal.orders')}>
          {orders.items.map(({ id, number, state, sentAt, totals }) => (
            <ListItem
              key={id}
              label={<Link href={portalOrderAddress(id)}>{number}</Link>}
              description={(
                <VStack gap={1}>
                  <HStack><Badge variant={ORDER_COLORS[state]} label={t(`portal.orderStates.${state}`)} /></HStack>
                  <Text>{t('portal.sentOn', { when: dateTime(sentAt) })}</Text>
                  <Text>{t('purchases.withTax', { amount: money(totals.gross, totals.currency) })}</Text>
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {orders && orders.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={orders.total} pageSize={PAGE_SIZE} />
      )}
    </Page>
  );
}

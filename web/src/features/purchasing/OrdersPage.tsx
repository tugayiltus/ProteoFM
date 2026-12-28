import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf, type Entry } from '../assets/assets';
import { PurchasingLinks } from './PurchasingLinks';
import { VendorPicker } from './VendorPicker';
import {
  NEW_ORDER_ADDRESS, ORDER_COLORS, ORDER_STATES, orderAddress, useOrders, usePurchaseQueues, type Order,
} from './purchasing';
import { useMoney } from './useMoney';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const TEXT_WIDTH = 160;

/** The orders that the person buys, decides or receives. The server leaves out the rest. */
export default function OrdersPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { date } = useDates();
  const { money } = useMoney();
  const address = useAddressFilter();
  const queues = usePurchaseQueues();
  const [vendor, setVendor] = useState<Entry | null>(null);
  const state = oneOf(ORDER_STATES, address.text('state'));
  const queueId = address.id('queue');
  const { data, error } = useOrders({ state, queueId, vendorId: address.id('vendor'), facilityId: null }, address.page);
  return (
    <Page title={t('purchases.orders')} actions={<PurchasingLinks />}>
      <Text color="secondary">{t('purchases.ordersHelp')}</Text>
      {isAllowedSomewhere(account, 'ManagePurchases') && <Link href={NEW_ORDER_ADDRESS}>{t('purchases.addOrder')}</Link>}
      {!error && <ProblemBanner error={queues.error} />}
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('locations.state')}
              value={state}
              placeholder={t('members.anyState')}
              options={ORDER_STATES.map((value) => ({ value, label: t(`purchases.orderStates.${value}`) }))}
              onChange={(value) => address.change('state', value)}
              hasClear
            />
            <Selector
              label={t('purchases.queue')}
              value={queueId}
              placeholder={t('purchases.anyQueue')}
              options={(queues.data ?? []).map(({ id, name, isMine }) => ({ value: id, label: isMine ? t('purchases.ownQueue', { name }) : name }))}
              onChange={(value) => address.change('queue', value)}
              hasClear
              hasSearch
            />
            {isAllowedSomewhere(account, 'ViewVendors') && (
              <VendorPicker
                value={vendor}
                onChange={(next) => {
                  setVendor(next);
                  address.change('vendor', next?.id ?? null);
                }}
              />
            )}
          </>
        )}
        none={t('purchases.noOrders')}
        error={error}
        data={data}
      >
        <Table<Order & Record<string, unknown>>
          aria-label={t('purchases.orders')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'number',
              header: t('purchases.order'),
              width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, number, state: now, createdAt }) => (
                <VStack gap={1}>
                  <Link href={orderAddress(id)}>{number}</Link>
                  <HStack><Badge variant={ORDER_COLORS[now]} label={t(`purchases.orderStates.${now}`)} /></HStack>
                  <Text color="secondary">{date(createdAt)}</Text>
                </VStack>
              ),
            },
            {
              key: 'vendor',
              header: t('vendors.vendor'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ vendor: { name } }) => <Text>{name}</Text>,
            },
            {
              key: 'warehouse',
              header: t('purchases.deliverTo'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ warehouse, queue }) => (
                <VStack gap={1}>
                  <Text>{warehouse.name}</Text>
                  <Text color="secondary">{queue?.name ?? t('purchases.noQueue')}</Text>
                </VStack>
              ),
            },
            {
              key: 'totals',
              header: t('purchases.total'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ totals }) => (totals === null ? <Text>{t('purchases.hiddenPrice')}</Text> : (
                <VStack gap={1}>
                  <Text>{t('purchases.withTax', { amount: money(totals.gross, totals.currency) })}</Text>
                  <Text color="secondary">{t('purchases.withoutTax', { amount: money(totals.net, totals.currency) })}</Text>
                </VStack>
              )),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}

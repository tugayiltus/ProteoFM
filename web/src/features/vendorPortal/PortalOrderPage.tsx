import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useAmounts } from '../parts/useAmounts';
import { AnswerDialog } from '../purchasing/AnswerDialog';
import { AnswerList } from '../purchasing/AnswerList';
import { answersFor } from '../purchasing/answers';
import { ORDER_COLORS } from '../purchasing/purchasing';
import { useMoney } from '../purchasing/useMoney';
import { isGone, PORTAL_ORDERS_ADDRESS, usePortalOrder, usePortalOrderChanges, type PortalOrder } from './portal';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const AMOUNT_WIDTH = 140;

type Line = PortalOrder['lines'][number];

function Lines({ order: { lines, totals } }: { order: PortalOrder }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { money, percent } = useMoney();
  return (
    <RecordTable<{ id: string; line: Line } & Record<string, unknown>>
      aria-label={t('purchases.lines')}
      // A line has no id for the vendor. The lines of a sent version never change their order.
      data={lines.map((line, index) => ({ id: String(index), line }))}
      idKey="id"
      columns={[
        {
          key: 'part',
          header: t('parts.part'),
          width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ line: { sku, partName, vendorCode } }) => (
            <VStack gap={1}>
              <Text>{partName}</Text>
              <Text color="secondary">{vendorCode ? t('portal.yourCode', { code: vendorCode, sku }) : sku}</Text>
            </VStack>
          ),
        },
        {
          key: 'quantity',
          header: t('stock.quantity'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ line: { quantity, received, unit } }) => (
            <VStack gap={1}>
              <Text>{amount(quantity, unit)}</Text>
              {received > 0 && <Text color="secondary">{t('purchases.receivedOf', { amount: amount(received, unit) })}</Text>}
            </VStack>
          ),
        },
        {
          key: 'price',
          header: t('purchases.prices'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ line: { net, tax, price, unit } }) => (
            <VStack gap={1}>
              <Text>{t('purchases.withoutTax', { amount: money(net, totals.currency) })}</Text>
              <Text color="secondary">{t('purchases.taxOf', { amount: money(tax, totals.currency), rate: percent(price.taxPercent) })}</Text>
              <Text color="secondary">
                {t('purchases.priceForPack', { price: money(price.packPrice, totals.currency), size: amount(price.packSize, unit) })}
              </Text>
            </VStack>
          ),
        },
      ]}
    />
  );
}

function Order({ order }: { order: PortalOrder }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { money } = useMoney();
  const { answer, refresh } = usePortalOrderChanges(order.id);
  const [isAnswering, setAnswering] = useState(false);
  useFocusAfter(isAnswering);
  const { state, totals, deliveryAddress, invoiceAddress, note, sentAt, updates } = order;
  return (
    <VStack gap={6}>
      <HStack><Badge variant={ORDER_COLORS[state]} label={t(`portal.orderStates.${state}`)} /></HStack>
      {answersFor(state).length > 0 && (
        <HStack><Button label={t('portal.answerOrder')} variant="primary" onClick={() => setAnswering(true)} /></HStack>
      )}
      <DetailColumns
        facts={(
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('purchases.sent')}>{dateTime(sentAt)}</MetadataListItem>
            <MetadataListItem label={t('purchases.netTotal')}>{money(totals.net, totals.currency)}</MetadataListItem>
            <MetadataListItem label={t('purchases.taxTotal')}>{money(totals.tax, totals.currency)}</MetadataListItem>
            <MetadataListItem label={t('purchases.grossTotal')}>{money(totals.gross, totals.currency)}</MetadataListItem>
            <MetadataListItem label={t('purchases.deliveryAddress')}>{deliveryAddress}</MetadataListItem>
            <MetadataListItem label={t('purchases.invoiceAddress')}>{invoiceAddress}</MetadataListItem>
            {note && <MetadataListItem label={t('portal.orderNote')}>{note}</MetadataListItem>}
          </MetadataList>
        )}
      >
        <SettingsGroup title={t('purchases.lines')}><Lines order={order} /></SettingsGroup>
        <SettingsGroup title={t('portal.yourAnswers')}><AnswerList updates={updates} none={t('portal.noAnswers')} /></SettingsGroup>
      </DetailColumns>
      {isAnswering && (
        <AnswerDialog order={order} subtitle={t('portal.answerHelp')} send={answer} refresh={refresh} onClose={() => setAnswering(false)} />
      )}
    </VStack>
  );
}

/** One order as it was sent. It names no request, no approval and nobody from inside. */
export default function PortalOrderPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = usePortalOrder(id);
  const gone = isGone(error);
  const order = gone ? undefined : data;
  return (
    <Page
      title={order ? t('purchases.orderNumber', { number: order.number }) : t('purchases.order')}
      actions={<Link href={PORTAL_ORDERS_ADDRESS}>{t('portal.orders')}</Link>}
    >
      <ProblemBanner error={gone ? null : error} />
      {gone && <EmptyState title={t('portal.orderGone')} description={t('portal.orderGoneHelp')} headingLevel={2} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {order && <Order key={id} order={order} />}
    </Page>
  );
}

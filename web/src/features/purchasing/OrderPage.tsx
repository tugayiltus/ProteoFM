import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedSomewhere } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { vendorAddress } from '../vendors/vendors';
import { AnswerList } from './AnswerList';
import { OrderSteps } from './OrderSteps';
import { OrderVersions } from './OrderVersions';
import { ReceiptList } from './ReceiptList';
import { ORDER_COLORS, ORDERS_ADDRESS, useOrder, type OrderDetails } from './purchasing';

function OrderContent({ details }: { details: OrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const { order, sentAt, sentVersion, closedAt, closeReason, updates, receipts } = details;
  const { vendor, warehouse, queue, state } = order;
  return (
    <VStack gap={6}>
      <HStack><Badge variant={ORDER_COLORS[state]} label={t(`purchases.orderStates.${state}`)} /></HStack>
      <OrderSteps details={details} />
      <DetailColumns
        facts={(
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('vendors.vendor')}>
              {isAllowedSomewhere(account, 'ViewVendors') ? <Link href={vendorAddress(vendor.id)}>{vendor.name}</Link> : vendor.name}
            </MetadataListItem>
            <MetadataListItem label={t('purchases.deliverTo')}>{warehouse.name}</MetadataListItem>
            <MetadataListItem label={t('purchases.queue')}>{queue?.name ?? t('purchases.noQueue')}</MetadataListItem>
            {sentAt && sentVersion !== null && (
              <MetadataListItem label={t('purchases.sent')}>{t('purchases.sentAs', { number: sentVersion, when: dateTime(sentAt) })}</MetadataListItem>
            )}
            {closedAt && <MetadataListItem label={t('purchases.orderStates.Closed')}>{dateTime(closedAt)}</MetadataListItem>}
            {closeReason && <MetadataListItem label={t('approvals.reason')}>{closeReason}</MetadataListItem>}
          </MetadataList>
        )}
      >
        {receipts.length > 0 && <SettingsGroup title={t('purchases.receipts')} help={t('purchases.receiptsHelp')}><ReceiptList details={details} /></SettingsGroup>}
        <OrderVersions details={details} />
        {sentAt && <SettingsGroup title={t('purchases.vendorAnswers')}><AnswerList updates={updates} none={t('purchases.noAnswers')} /></SettingsGroup>}
      </DetailColumns>
    </VStack>
  );
}

/** One order with its versions, its decisions and what the vendor said. */
export default function OrderPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useOrder(id);
  return (
    <Page
      title={data ? t('purchases.orderNumber', { number: data.order.number }) : t('purchases.order')}
      actions={<Link href={ORDERS_ADDRESS}>{t('purchases.orders')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <OrderContent key={id} details={data} />}
    </Page>
  );
}

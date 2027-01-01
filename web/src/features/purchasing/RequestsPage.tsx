import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { PartName, WorkName } from '../parts/PartName';
import { useAmounts } from '../parts/useAmounts';
import { PreparedRequest } from './PreparedRequest';
import { PurchasingLinks } from './PurchasingLinks';
import { ReasonDialog } from './ReasonDialog';
import { RequestDialog } from './RequestDialog';
import {
  PURCHASING_ADDRESS, compareRequestAddress, orderRequestAddress, REQUEST_COLORS, REQUEST_STATES, usePurchaseChanges, usePurchaseQueues, usePurchaseRequests,
  type PurchaseRequest,
} from './purchasing';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const TEXT_WIDTH = 160;

/** Why the part is wanted and by whom. */
function Reason({ request }: { request: PurchaseRequest }) {
  const { t } = useTranslation();
  const { day, date } = useDates();
  const { isFromStock, workOrderId, workOrderNumber, neededOn, note, requestedBy, createdAt, cancelReason } = request;
  return (
    <VStack gap={1}>
      {isFromStock && <Text>{t('purchases.fromStock')}</Text>}
      {workOrderNumber && <WorkName id={workOrderId} number={workOrderNumber} />}
      {neededOn && <Text>{t('purchases.neededBy', { day: day(neededOn) })}</Text>}
      {note && <Text>{note}</Text>}
      {cancelReason && <Text>{t('purchases.cancelledBecause', { reason: cancelReason })}</Text>}
      <Text color="secondary">{[requestedBy, date(createdAt)].filter(Boolean).join(' · ')}</Text>
    </VStack>
  );
}

/** The requests of the own queues and the own requests. The server leaves out what belongs to other purchasers. */
export default function RequestsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { amount } = useAmounts();
  const address = useAddressFilter();
  const state = oneOf(REQUEST_STATES, address.text('state'));
  const queueId = address.id('queue');
  const partId = address.id('part');
  const workOrderId = address.id('work');
  const queues = usePurchaseQueues();
  const { data, error } = usePurchaseRequests({ state, queueId, partId, workOrderId }, address.page);
  const { cancelRequest } = usePurchaseChanges();
  const [open, setOpen] = useState<PurchaseRequest | 'ask' | null>(null);
  // Another page can lead here with a part that is missing. The person still decides whether to send the request.
  const askedPart = address.id('ask');
  const askedSite = address.id('site');
  const askedQuantity = Number(address.text('quantity'));
  const isPrepared = askedPart !== null && askedSite !== null && isAllowedIn(account, 'RequestPurchases', askedSite);
  const close = () => setOpen(null);
  useFocusAfter(open !== null || isPrepared);
  return (
    <Page
      title={t('purchases.requests')}
      actions={(
        <>
          <PurchasingLinks />
          {isAllowedSomewhere(account, 'RequestPurchases') && <Button label={t('purchases.ask')} variant="primary" onClick={() => setOpen('ask')} />}
        </>
      )}
    >
      <Text color="secondary">{t('purchases.requestsHelp')}</Text>
      {!error && <ProblemBanner error={queues.error} />}
      {isPrepared && (
        <PreparedRequest
          workOrderId={workOrderId}
          partId={askedPart}
          facilityId={askedSite}
          quantity={askedQuantity > 0 ? askedQuantity : null}
          onClose={() => address.changeAll({ ask: null, site: null, quantity: null })}
        />
      )}
      {(partId ?? workOrderId) && (
        <HStack gap={2} wrap="wrap">
          <Text>{t(partId ? 'purchases.onlyPart' : 'purchases.onlyWork')}</Text>
          <Link href={PURCHASING_ADDRESS}>{t('purchases.showAll')}</Link>
        </HStack>
      )}
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('locations.state')}
              value={state}
              placeholder={t('members.anyState')}
              options={REQUEST_STATES.map((value) => ({ value, label: t(`purchases.requestStates.${value}`) }))}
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
          </>
        )}
        none={t('purchases.noRequests')}
        error={error}
        data={data}
      >
        <RecordTable<PurchaseRequest & Record<string, unknown>>
          aria-label={t('purchases.requests')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'partName',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId: part, sku, partName, state: now }) => (
                <VStack gap={1}>
                  <PartName id={part} sku={sku} name={partName} />
                  <HStack><Badge variant={REQUEST_COLORS[now]} label={t(`purchases.requestStates.${now}`)} /></HStack>
                </VStack>
              ),
            },
            {
              key: 'quantity',
              header: t('stock.quantity'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ quantity, unit, vendor }) => (
                <VStack gap={1}>
                  <Text>{amount(quantity, unit)}</Text>
                  {vendor && <Text color="secondary">{t('purchases.proposedVendor', { name: vendor.name })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'queue',
              header: t('purchases.queue'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ queue }) => <Text>{queue?.name ?? t('purchases.noQueue')}</Text>,
            },
            {
              key: 'createdAt',
              header: t('purchases.why'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (request) => <Reason request={request} />,
            },
            {
              key: 'mayCancel',
              header: t('purchases.steps'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (request) => (request.state !== 'Open' ? null : (
                <VStack gap={2}>
                  {isAllowedIn(account, 'ManagePurchases', request.facilityId) && (
                    <>
                      <Link href={compareRequestAddress(request)}>{t('purchases.compareOne', { sku: request.sku })}</Link>
                      <Link href={orderRequestAddress(request)}>{t('purchases.orderOne', { sku: request.sku })}</Link>
                    </>
                  )}
                  {request.mayCancel && (
                    <HStack><Button label={t('purchases.cancelOne', { sku: request.sku })} onClick={() => setOpen(request)}>{t('rowActions.cancel')}</Button></HStack>
                  )}
                </VStack>
              )),
            },
          ]}
        />
      </ListFrame>
      {open === 'ask' && <RequestDialog onClose={close} />}
      {open !== null && open !== 'ask' && (
        <ReasonDialog
          title={t('purchases.cancelRequest')}
          subtitle={open.partName}
          help={t('purchases.cancelHelp')}
          send={(reason) => cancelRequest(open.id, { version: open.version, reason })}
          onClose={close}
        />
      )}
    </Page>
  );
}

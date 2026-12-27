import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useForm } from '../../shell/useForm';
import type { Entry } from '../assets/assets';
import { partEntry, useAllWarehouses, usePart, type PartEntry } from '../parts/parts';
import { useNumbers } from '../parts/useNumbers';
import { useVendor } from '../vendors/vendors';
import { OrderFields } from './OrderFields';
import { SiteSelector } from './SiteSelector';
import { VendorPicker } from './VendorPicker';
import { contentOf, numbersOf, requiredOf, startValues, type OrderStart } from './orderContent';
import { orderAddress, ORDERS_ADDRESS, usePurchaseChanges, usePurchaseQueues } from './purchasing';
import { useLines } from './useLines';

interface Start { facilityId: string; vendor: Entry | null; part: PartEntry | null; line: OrderStart }

function NewOrder({ start }: { start: Start }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { addOrder } = usePurchaseChanges();
  const numbers = useNumbers();
  const lines = useLines(1);
  const stores = useAllWarehouses();
  const queues = usePurchaseQueues();
  const [vendor, setVendor] = useState(start.vendor);
  const form = useForm<string>({
    initial: { facilityId: start.facilityId, warehouseId: '', vendorId: start.vendor?.id ?? '', queueId: '', ...startValues(start.line) },
    required: (values) => ['facilityId', 'warehouseId', 'vendorId', ...requiredOf(values, lines.lines)],
    submit: async (values) => {
      numbers.check(numbersOf(values, lines.lines));
      const { facilityId = '', warehouseId = '', vendorId = '', queueId = '' } = values;
      // A repeat after a lost answer only confirms the order. The list shows it then.
      let id: string | undefined;
      await lines.send(async () => {
        id = await addOrder({ facilityId, warehouseId, vendorId, queueId: queueId || null, ...contentOf(values, lines.lines) });
      });
      await navigate(id ? orderAddress(id) : ORDERS_ADDRESS, { replace: true });
    },
  });
  const { facilityId = '', queueId = '', vendorId = '' } = form.values;
  const site = form.field('facilityId');
  const ownQueues = (queues.data ?? []).filter((queue) => queue.facilityId === facilityId && queue.isActive && queue.isMine);
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={stores.error ?? queues.error} />
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('purchases.order')}>
            <SiteSelector
              permissions={['ManagePurchases']}
              field={{
                ...site,
                onChange: (next) => {
                  site.onChange(next);
                  // A store and a queue belong to one site.
                  form.set('warehouseId', '');
                  form.set('queueId', '');
                },
              }}
            />
            <Selector
              {...form.field('warehouseId')}
              label={t('purchases.deliverTo')}
              placeholder={t('common.choose')}
              options={(stores.data ?? []).filter((store) => store.isActive && store.facilityId === facilityId)
                .map(({ id, code, name }) => ({ value: id, label: `${code} · ${name}` }))}
            />
            <VendorPicker
              value={vendor}
              onChange={(next) => {
                setVendor(next);
                form.set('vendorId', next?.id ?? '');
                // A price belongs to one vendor.
                lines.lines.forEach((line) => form.set(`${line}.source`, ''));
              }}
              status={form.field('vendorId').status}
              isRequired
            />
            {ownQueues.length > 0 && (
              <Selector
                label={t('purchases.queue')}
                description={t('purchases.orderQueueHelp')}
                placeholder={t('purchases.queueOfRequests')}
                value={queueId || null}
                onChange={(value) => form.set('queueId', value ?? '')}
                options={ownQueues.map(({ id, name }) => ({ value: id, label: name }))}
                hasClear
              />
            )}
          </SettingsGroup>
          <OrderFields
            form={form}
            numbers={numbers}
            lines={lines}
            facilityId={facilityId}
            vendorId={vendorId}
            parts={start.part ? [start.part] : []}
          />
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('purchases.saveDraft')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}

/** Reads what the address names, so that the form starts with the names of the part and of the vendor. */
function useStart() {
  const address = useAddressFilter();
  const partId = address.id('part');
  const vendorId = address.id('vendor');
  const part = usePart(partId);
  const vendor = useVendor(vendorId);
  const isWaiting = (partId !== null && part.isPending) || (vendorId !== null && vendor.isPending);
  const start: Start = {
    facilityId: address.id('site') ?? '',
    vendor: vendor.data ? { id: vendor.data.id, label: vendor.data.name } : null,
    part: part.data ? partEntry(part.data.part) : null,
    line: {
      partId: part.data?.part.id ?? '', quantity: address.text('quantity') ?? '', requestId: address.id('request') ?? '',
      quoteLineId: address.id('offer') ?? '', currency: address.text('currency') ?? '',
    },
  };
  return { start: isWaiting ? null : start, error: part.error ?? vendor.error };
}

/** An order starts as a draft. It has no effect until somebody else has approved it and it was sent. */
export default function NewOrderPage() {
  const { t } = useTranslation();
  const { start, error } = useStart();
  return (
    <Page title={t('purchases.addOrder')} actions={<Link href={ORDERS_ADDRESS}>{t('purchases.orders')}</Link>}>
      <ProblemBanner error={error} />
      {start ? <NewOrder start={start} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}

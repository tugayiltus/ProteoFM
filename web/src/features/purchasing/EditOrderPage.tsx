import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { isConflict } from '../../api/queries';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { partEntry } from '../parts/parts';
import { useNumbers } from '../parts/useNumbers';
import { OrderFields } from './OrderFields';
import { contentOf, editedValues, numbersOf, requiredOf } from './orderContent';
import { orderAddress, useOrder, usePurchaseChanges, type Order, type OrderVersion } from './purchasing';
import { useLines } from './useLines';

function EditOrder({ order, version, onReload }: { order: Order; version: OrderVersion; onReload: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  // What the person started from. A newer state of the order must not take its place while somebody types.
  const [start] = useState({ order, version });
  const { changeOrder } = usePurchaseChanges();
  const numbers = useNumbers();
  const lines = useLines(start.version.lines.length);
  const form = useForm<string>({
    initial: editedValues(start.version),
    required: (values) => requiredOf(values, lines.lines),
    submit: async (values) => {
      numbers.check(numbersOf(values, lines.lines));
      await lines.send(() => changeOrder(start.order.id, { version: start.order.version, ...contentOf(values, lines.lines) }));
      await navigate(orderAddress(start.order.id), { replace: true });
    },
  });
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner
        error={form.error}
        endContent={isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
      />
      <Unconfirmed error={form.error} />
      <Text color="secondary">{t('purchases.fixedParts', { vendor: start.order.vendor.name, store: start.order.warehouse.name })}</Text>
      <form {...form.formProps}>
        <VStack gap={6}>
          <OrderFields
            form={form}
            numbers={numbers}
            lines={lines}
            facilityId={start.order.facilityId}
            vendorId={start.order.vendor.id}
            parts={start.version.lines.map(({ partId, sku, partName, unit }) => partEntry({ id: partId, sku, name: partName, unit }))}
            before={start.version.lines}
          />
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('purchases.saveDraft')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}

/** Changes the draft of an order. A version that was submitted stays as it is; the server makes a new one. */
export default function EditOrderPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useOrder(id);
  const [round, setRound] = useState(0);
  const [isOpen, setOpen] = useState(false);
  const reload = async () => {
    await refetch();
    setOpen(false);
    setRound((count) => count + 1);
  };
  const version = data?.versions.find(({ number }) => number === data.order.currentVersion);
  const mayChange = data?.actions.includes('Change') ?? false;
  // Once open, the form stays until the person leaves, so that saving does not replace it by the hint below.
  if (mayChange && !isOpen) {
    setOpen(true);
  }

  return (
    <Page title={t('purchases.editOrder')} actions={<Link href={orderAddress(id)}>{t('purchases.backToOrder')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !isOpen && <Banner status="info" title={t('purchases.notADraft')} description={t('purchases.notADraftHelp')} />}
      {data && version && isOpen && <EditOrder key={`${id} ${round}`} order={data.order} version={version} onReload={() => void reload()} />}
    </Page>
  );
}

import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import { partLabel, useBins } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import { useNumbers } from '../parts/useNumbers';
import { PurchaseDialog } from './PurchaseDialog';
import { chosenLines, quantityOf, restOf } from './goods';
import { usePurchaseChanges, type OrderDetails } from './purchasing';
import { sendLines } from './useLines';

const TOO_MUCH = 'purchase.more_than_ordered';

/** Books what arrived. A line without a quantity did not come with this delivery. */
export function ReceiveDialog({ details: { order, versions }, onClose }: { details: OrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { receiveOrder } = usePurchaseChanges();
  const numbers = useNumbers();
  const bins = useBins(order.warehouse.id);
  // A repeated try after a lost answer must send the same, so that it books once. So the dialog keeps what it started from.
  const [{ version, orderVersion, lines }] = useState(() => ({
    version: order.version,
    orderVersion: order.currentVersion,
    lines: (versions.find(({ number }) => number === order.currentVersion)?.lines ?? [])
      .map((line, index) => ({ ...line, name: `line${index}`, rest: restOf(line.quantity, line.received) }))
      .filter(({ rest }) => rest > 0),
  }));
  const form = useForm<string>({
    initial: { deliveryNote: '', ...Object.fromEntries(lines.flatMap(({ name }) => [[quantityOf(name), ''], [`${name}.binId`, '']])) as Record<string, string> },
    required: (values) => lines.filter(({ name }) => values[quantityOf(name)]).map(({ name }) => `${name}.binId`),
    submit: async (values) => {
      numbers.check(lines.map(({ name }) => quantityOf(name)));
      const arrived = chosenLines(lines, values, TOO_MUCH);
      await sendLines(arrived.map(({ name }) => name), () => receiveOrder(order.id, {
        version, orderVersion, deliveryNote: values.deliveryNote?.trim() || null,
        lines: arrived.map(({ id, name, quantity }) => ({ orderLineId: id, binId: values[`${name}.binId`] ?? '', quantity })),
      }));
      onClose();
    },
  });
  const options = (bins.data ?? []).filter(({ isActive }) => isActive).map(({ id, code }) => ({ value: id, label: code }));
  return (
    <PurchaseDialog title={t('purchases.do.Receive')} subtitle={order.warehouse.name} saveLabel={t('purchases.book')} form={form} onClose={onClose}>
      <ProblemBanner error={bins.error} />
      <Text color="secondary">{t('purchases.receiveHelp')}</Text>
      {lines.map(({ id, name, sku, partName, unit, rest }) => (
        <VStack key={id} gap={3} role="group" aria-label={sku}>
          <Text weight="semibold">{partLabel({ sku, name: partName })}</Text>
          <NumberField
            label={t('stock.quantity')}
            description={t('purchases.stillExpected', { amount: amount(rest, unit) })}
            field={form.field(quantityOf(name))}
            numbers={numbers}
            units={t(`parts.unitShort.${unit}`)}
          />
          <Selector {...form.field(`${name}.binId`)} label={t('warehouses.bin')} placeholder={t('common.choose')} options={options} />
        </VStack>
      ))}
      <TextInput {...form.field('deliveryNote')} label={t('purchases.deliveryNote')} />
    </PurchaseDialog>
  );
}

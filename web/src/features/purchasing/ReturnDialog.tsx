import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useForm } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import { partLabel } from '../parts/parts';
import { useAmounts } from '../parts/useAmounts';
import { useNumbers } from '../parts/useNumbers';
import { PurchaseDialog } from './PurchaseDialog';
import { chosenLines, quantityOf } from './goods';
import { usePurchaseChanges, type OrderLine, type Receipt } from './purchasing';
import { sendLines } from './useLines';

const TOO_MUCH = 'purchase.more_than_received';

/** Sends goods of one delivery back to the vendor. They leave the bin in which they were booked. */
export function ReturnDialog({ receipt, version: current, orderLines, onClose }: {
  receipt: Receipt; version: number; orderLines: ReadonlyMap<string, OrderLine>; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { returnGoods } = usePurchaseChanges();
  const numbers = useNumbers();
  // A repeated try after a lost answer must send the same, so that it books once. So the dialog keeps what it started from.
  const [{ version, lines }] = useState(() => ({
    version: current,
    lines: receipt.lines.filter(({ returnable }) => returnable > 0)
      .map((line, index) => ({ ...line, name: `line${index}`, rest: line.returnable, ordered: orderLines.get(line.orderLineId) })),
  }));
  const form = useForm<string>({
    initial: { reason: '', ...Object.fromEntries(lines.map(({ name }) => [quantityOf(name), ''])) as Record<string, string> },
    required: ['reason'],
    submit: async (values) => {
      numbers.check(lines.map(({ name }) => quantityOf(name)));
      const back = chosenLines(lines, values, TOO_MUCH);
      await sendLines(back.map(({ name }) => name), () => returnGoods(receipt.id, {
        version, reason: values.reason?.trim() ?? '', lines: back.map(({ id, quantity }) => ({ receiptLineId: id, quantity })),
      }));
      onClose();
    },
  });
  return (
    <PurchaseDialog title={t('purchases.returnGoods')} saveLabel={t('purchases.book')} form={form} onClose={onClose}>
      <Text color="secondary">{t('purchases.returnHelp')}</Text>
      {lines.map(({ id, name, rest, bin, ordered }) => ordered && (
        <VStack key={id} gap={3} role="group" aria-label={ordered.sku}>
          <Text weight="semibold">{partLabel({ sku: ordered.sku, name: ordered.partName })}</Text>
          <NumberField
            label={t('stock.quantity')}
            description={t('purchases.stillThere', { amount: amount(rest, ordered.unit), bin: bin.name })}
            field={form.field(quantityOf(name))}
            numbers={numbers}
            units={t(`parts.unitShort.${ordered.unit}`)}
          />
        </VStack>
      ))}
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </PurchaseDialog>
  );
}

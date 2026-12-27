import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useAmounts } from '../parts/useAmounts';
import { ReasonDialog } from './ReasonDialog';
import { ReturnDialog } from './ReturnDialog';
import { usePurchaseChanges, type OrderDetails, type Receipt } from './purchasing';

const KIND_COLORS = { Receipt: 'success', Return: 'warning', Reversal: 'neutral' } as const satisfies Record<Receipt['kind'], string>;

/** Every delivery, return and reversal of an order, the latest first. Nothing is taken out of this list. */
export function ReceiptList({ details: { order, versions, receipts } }: { details: OrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const { amount } = useAmounts();
  const { reverseReceipt } = usePurchaseChanges();
  const [asked, setAsked] = useState<{ name: 'return' | 'reverse'; receipt: Receipt; version: number } | null>(null);
  useFocusAfter(asked !== null);
  const close = () => setAsked(null);
  const orderLines = new Map(versions.flatMap(({ lines }) => lines.map((line) => [line.id, line] as const)));
  const mayReceive = isAllowedIn(account, 'ReceiveStock', order.facilityId);
  const latest = [...receipts].sort((one, other) => other.recordedAt.localeCompare(one.recordedAt));
  return (
    <VStack gap={5}>
      {latest.map((receipt) => {
        const { id, kind, recordedAt, recordedBy, deliveryNote, reason, mayReverse, lines } = receipt;
        const when = dateTime(recordedAt);
        return (
          <VStack key={id} gap={2} role="group" aria-label={`${t(`purchases.receiptKinds.${kind}`)}, ${when}`}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Badge variant={KIND_COLORS[kind]} label={t(`purchases.receiptKinds.${kind}`)} />
              <Text>{when}</Text>
              {recordedBy && <Text color="secondary">{recordedBy}</Text>}
            </HStack>
            {lines.map(({ id: lineId, orderLineId, bin, quantity }) => {
              const ordered = orderLines.get(orderLineId);
              return ordered && (
                <Text key={lineId}>
                  {t('purchases.receiptLine', { sku: ordered.sku, amount: amount(Math.abs(quantity), ordered.unit), bin: bin.name })}
                </Text>
              );
            })}
            {deliveryNote && <Text color="secondary">{t('purchases.deliveryNoteOf', { note: deliveryNote })}</Text>}
            {reason && <Text>{t('purchases.because', { reason })}</Text>}
            <HStack gap={2} wrap="wrap">
              {mayReceive && lines.some(({ returnable }) => returnable > 0) && (
                <Button label={t('purchases.returnGoods')} onClick={() => setAsked({ name: 'return', receipt, version: order.version })} />
              )}
              {mayReverse && (
                <Button label={t('purchases.reverse')} onClick={() => setAsked({ name: 'reverse', receipt, version: order.version })} />
              )}
            </HStack>
          </VStack>
        );
      })}
      {asked?.name === 'return' && (
        <ReturnDialog receipt={asked.receipt} version={asked.version} orderLines={orderLines} onClose={close} />
      )}
      {asked?.name === 'reverse' && (
        <ReasonDialog
          title={t('purchases.reverse')}
          subtitle={dateTime(asked.receipt.recordedAt)}
          help={t('purchases.reverseHelp')}
          send={(reason) => reverseReceipt(asked.receipt.id, { version: asked.version, reason })}
          onClose={close}
        />
      )}
    </VStack>
  );
}

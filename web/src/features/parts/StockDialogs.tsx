import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { SerialFields } from './SerialFields';
import { BinFields, NumberField, PartPicker, StockDialog } from './StockFields';
import { useWorkMaterials } from './materials';
import {
  binLabel, freeOf, outstandingOf, partLabel, useSerialsOut, useStockChanges, type MovementItem, type PartEntry, type ReservationItem, type StockItem,
} from './parts';
import { useAmounts } from './useAmounts';
import { useNumbers } from './useNumbers';

const named = ({ sku, partName }: { sku: string; partName: string }) => partLabel({ sku, name: partName });
const orNull = (text: string) => text.trim() || null;

/** The scanned code and the numbers of the pieces. What nobody entered is left out. */
const piecesOf = ({ code, serials }: { code: string; serials: string }) => {
  const entered = serials.split('\n').map((line) => line.trim()).filter((line) => line !== '');
  return { ...(code.trim() && { code: code.trim() }), ...(entered.length > 0 && { serials: entered }) };
};

/** Takes parts into a bin, or writes down how many lie there. Without a line of the stock the person chooses the part and the bin. */
export function EntryDialog({ what, part: firstPart = null, warehouseId = '', line, onClose }: {
  what: 'receive' | 'count'; part?: PartEntry | null; warehouseId?: string; line?: StockItem; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const { receive, count } = useStockChanges();
  const [part, setPart] = useState(line ? { id: line.partId, label: named(line), unit: line.unit } : firstPart);
  const isCount = what === 'count';
  const form = useForm({
    initial: {
      partId: part?.id ?? '', warehouseId: line?.warehouseId ?? warehouseId, binId: line?.binId ?? '', quantity: '', reason: '',
    },
    serverNames: isCount ? { quantity: 'counted' } : {},
    // A difference needs its reason. Where the page does not know the quantity, the server asks for it.
    required: ({ quantity }) => [
      'partId', 'warehouseId', 'binId', 'quantity', ...(isCount && line && quantity !== '' && Number(quantity) !== line.onHand ? ['reason' as const] : []),
    ],
    submit: async ({ partId, binId, quantity, reason }) => {
      numbers.check(['quantity']);
      await numbers.explain(['quantity', 'counted'], () => (isCount
        ? count({ partId, binId, counted: Number(quantity), reason: orNull(reason) })
        : receive({ partId, binId, quantity: Number(quantity), reason: orNull(reason) })));
      onClose();
    },
  });
  return (
    <StockDialog
      title={t(`stock.${what}`)}
      subtitle={line && `${named(line)}, ${binLabel(line)}`}
      saveLabel={t(`stock.${what}`)}
      form={form}
      onClose={onClose}
    >
      {!line && !firstPart && (
        <PartPicker
          value={part}
          onChange={(next) => {
            setPart(next);
            form.set('partId', next?.id ?? '');
          }}
          status={form.field('partId').status}
        />
      )}
      {!line && firstPart && <Text>{firstPart.label}</Text>}
      {!line && (
        <BinFields permission={isCount ? 'CountStock' : 'ReceiveStock'} warehouse={form.field('warehouseId')} bin={form.field('binId')} />
      )}
      {isCount && line && <Text>{t('stock.ledgerSays', { amount: amount(line.onHand, line.unit) })}</Text>}
      <NumberField
        label={t(isCount ? 'stock.counted' : 'stock.quantity')}
        field={form.field('quantity')}
        numbers={numbers}
        units={part ? t(`parts.unitShort.${part.unit}`) : undefined}
      />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t(isCount ? 'stock.countHelp' : 'stock.receiveHelp')} />
    </StockDialog>
  );
}

/** Moves parts to another bin, also in another store or site. The two halves are one change: when one fails, neither counts. */
export function TransferDialog({ line, to, onClose }: {
  line: StockItem; onClose: () => void;
  /** The store that misses some, and how many. */
  to?: { warehouseId: string; quantity: number };
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const { transfer } = useStockChanges();
  const form = useForm({
    initial: { warehouseId: to?.warehouseId ?? line.warehouseId, toBinId: '', quantity: to ? String(to.quantity) : '', reason: '' },
    required: ['warehouseId', 'toBinId', 'quantity'],
    submit: async ({ toBinId, quantity, reason }) => {
      numbers.check(['quantity']);
      await numbers.explain(['quantity'], () => transfer({
        partId: line.partId, fromBinId: line.binId, toBinId, quantity: Number(quantity), reason: orNull(reason),
      }));
      onClose();
    },
  });
  return (
    <StockDialog title={t('stock.transfer')} subtitle={named(line)} saveLabel={t('stock.transfer')} form={form} onClose={onClose}>
      <Text>{t('stock.fromBin', { bin: binLabel(line), amount: amount(freeOf(line), line.unit) })}</Text>
      <BinFields permission="TransferStock" warehouse={form.field('warehouseId')} bin={form.field('toBinId')} exceptId={line.binId} />
      <NumberField label={t('stock.quantity')} field={form.field('quantity')} numbers={numbers} units={t(`parts.unitShort.${line.unit}`)} />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </StockDialog>
  );
}

/** Hands out what work has reserved. */
export function IssueDialog({ reservation, onClose }: { reservation: ReservationItem; onClose: () => void }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { issue } = useStockChanges();
  const { data: materials } = useWorkMaterials(reservation.workOrderId);
  // The server refuses pieces without a number also when this answer is late.
  const needsSerial = materials?.parts.some(({ partId, needsSerial: isNeeded }) => partId === reservation.partId && isNeeded) ?? false;
  const form = useForm({
    initial: { code: '', quantity: reservation.remaining.toString(), serials: '', reason: '' },
    required: ['quantity', ...(needsSerial ? ['serials' as const] : [])],
    submit: async ({ quantity, reason, ...pieces }) => {
      numbers.check(['quantity']);
      await numbers.explain(['serials'], () => numbers.explain(['quantity'], () => issue({
        reservationId: reservation.id, quantity: Number(quantity), reason: orNull(reason), ...piecesOf(pieces),
      })), 'serial_count');
      onClose();
    },
  });
  return (
    <StockDialog title={t('stock.issue')} subtitle={named(reservation)} saveLabel={t('stock.issue')} form={form} onClose={onClose}>
      <Text>{binLabel(reservation)}</Text>
      <NumberField label={t('stock.quantity')} field={form.field('quantity')} numbers={numbers} units={t(`parts.unitShort.${reservation.unit}`)} />
      <SerialFields form={form} unit={reservation.unit} isNeeded={needsSerial} />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </StockDialog>
  );
}

/** Puts back what was issued and not used. */
export function ReturnDialog({ issue, onClose }: { issue: MovementItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const { giveBack } = useStockChanges();
  const { data: serialsOut = [], error: serialsError, isLoading } = useSerialsOut(issue);
  const needsSerial = serialsOut.length > 0;
  const form = useForm({
    initial: { warehouseId: issue.warehouseId, binId: issue.binId, code: '', quantity: '', serials: '', reason: '' },
    required: ['warehouseId', 'binId', 'quantity', ...(needsSerial ? ['serials' as const] : [])],
    submit: async ({ binId, quantity, reason, code, serials }) => {
      numbers.check(['quantity']);
      await numbers.explain(['serials'], () => numbers.explain(['quantity'], () => giveBack({
        issueId: issue.id, binId, quantity: Number(quantity), reason: orNull(reason), ...piecesOf({ code, serials }),
      })), 'serial_count');
      onClose();
    },
  });
  return (
    <StockDialog title={t('stock.return')} subtitle={named(issue)} saveLabel={t('stock.return')} form={form} onClose={onClose}>
      <Text>{t('stock.outstanding', { amount: amount(outstandingOf(issue), issue.unit) })}</Text>
      <BinFields permission="IssueStock" warehouse={form.field('warehouseId')} bin={form.field('binId')} />
      <NumberField label={t('stock.quantity')} field={form.field('quantity')} numbers={numbers} units={t(`parts.unitShort.${issue.unit}`)} />
      <ProblemBanner error={serialsError} />
      {isLoading && <Spinner label={t('common.loading')} />}
      <SerialFields form={form} unit={issue.unit} isNeeded={needsSerial} out={serialsOut} />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </StockDialog>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { PartName } from './PartName';
import { ReservationTable } from './ReservationTable';
import { ReturnDialog } from './StockDialogs';
import { NumberField, PartPicker, StockDialog } from './StockFields';
import {
  binLabel, freeOf, outstandingOf, partLabel, useMovements, useStockChanges, useStockOf, useWorkParts,
  type MovementItem, type PartEntry, type WorkPartItem,
} from './parts';
import { DECIMALS, useAmounts } from './useAmounts';
import { useNumbers } from './useNumbers';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const AMOUNT_WIDTH = 110;
const ACTIONS_WIDTH = 90;

type Row = WorkPartItem & Record<string, unknown>;

/** How much of a part the work needs. It holds nothing yet: reserving does that. */
function NeedDialog({ workOrderId, parts, edited, onClose }: {
  workOrderId: string; parts: WorkPartItem[]; edited: WorkPartItem | null; onClose: () => void;
}) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const { need } = useStockChanges();
  const [part, setPart] = useState<PartEntry | null>(edited && { id: edited.partId, label: partLabel(edited), unit: edited.unit });
  const planned = (id: string) => edited ?? parts.find(({ partId }) => partId === id);
  const form = useForm({
    initial: { partId: edited?.partId ?? '', quantity: edited?.needed.toString() ?? '' },
    required: ['partId', 'quantity'],
    submit: async ({ partId, quantity }) => {
      numbers.check(['quantity']);
      // A part that is planned already keeps its version, so that nobody overwrites the need of somebody else.
      const version = planned(partId)?.version ?? 0;
      await numbers.explain(['quantity'], () => need(workOrderId, partId, { quantity: Number(quantity), version }));
      onClose();
    },
  });
  const known = edited ? undefined : planned(form.values.partId);
  return (
    <StockDialog title={t(edited ? 'workParts.change' : 'workParts.add')} subtitle={edited ? partLabel(edited) : undefined} form={form} onClose={onClose}>
      {!edited && (
        <PartPicker
          value={part}
          onChange={(next) => {
            setPart(next);
            form.set('partId', next?.id ?? '');
          }}
          status={form.field('partId').status}
        />
      )}
      {known && known.needed > 0 && <Text>{t('workParts.neededNow', { amount: amount(known.needed, known.unit) })}</Text>}
      <NumberField
        label={t('workParts.needed')}
        description={t('workParts.neededHelp')}
        field={form.field('quantity')}
        numbers={numbers}
        units={part ? t(`parts.unitShort.${part.unit}`) : undefined}
      />
    </StockDialog>
  );
}

/** Holds a part in one bin for this work, so that no other work takes it. */
function ReserveDialog({ workOrder: { id, facilityId }, part, onClose }: { workOrder: WorkOrderDetails; part: WorkPartItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const numbers = useNumbers();
  const { reserve } = useStockChanges();
  const { data, error } = useStockOf(part.partId, facilityId);
  // Rounded to what the server counts, because 0.3 - 0.1 is not 0.2 for a computer.
  const missing = Math.max(0, Number((part.needed - part.reserved - part.used).toFixed(DECIMALS)));
  const form = useForm({
    initial: { binId: '', quantity: missing > 0 ? missing.toString() : '' },
    required: ['binId', 'quantity'],
    submit: async ({ binId, quantity }) => {
      numbers.check(['quantity']);
      await numbers.explain(['quantity'], () => reserve({ workOrderId: id, partId: part.partId, binId, quantity: Number(quantity) }));
      onClose();
    },
  });
  const bins = data?.filter((line) => freeOf(line) > 0);
  return (
    <StockDialog title={t('workParts.reserve')} subtitle={partLabel(part)} saveLabel={t('workParts.reserve')} form={form} onClose={onClose}>
      <ProblemBanner error={error} />
      {bins?.length === 0 && <Text color="secondary">{t('workParts.nothingFree')}</Text>}
      <Selector
        {...form.field('binId')}
        label={t('warehouses.bin')}
        placeholder={t('common.choose')}
        options={(bins ?? []).map((line) => ({
          value: line.binId, label: t('workParts.binWith', { bin: binLabel(line), amount: amount(freeOf(line), line.unit) }),
        }))}
        hasSearch
      />
      <NumberField label={t('stock.quantity')} field={form.field('quantity')} numbers={numbers} units={t(`parts.unitShort.${part.unit}`)} />
    </StockDialog>
  );
}

/** What was handed out for this work. What was not used goes back to a bin. */
function Issued({ workOrderId }: { workOrderId: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { dateTime } = useDates();
  const { amount } = useAmounts();
  const [page, setPage] = useState(1);
  const [returned, setReturned] = useState<MovementItem | null>(null);
  const { data, error } = useMovements({ workOrderId, kind: 'Issue' }, page);
  useFocusAfter(returned !== null);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && data.items.length > 0 && (
        <List hasDividers header={t('workParts.issued')} aria-label={t('workParts.issued')}>
          {data.items.map((item) => (
            <ListItem
              key={item.id}
              label={partLabel({ sku: item.sku, name: item.partName })}
              description={(
                <VStack gap={1}>
                  <Text>{`${amount(-item.quantity, item.unit)}, ${binLabel(item)}, ${dateTime(item.movedAt)}`}</Text>
                  {item.returned > 0 && <Text>{t('workParts.cameBack', { amount: amount(item.returned, item.unit) })}</Text>}
                  {outstandingOf(item) > 0 && isAllowedIn(account, 'IssueStock', item.facilityId) && (
                    <HStack><Button label={t('stock.returnOf', { sku: item.sku })} onClick={() => setReturned(item)} /></HStack>
                  )}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('workParts.issued') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
      {returned && <ReturnDialog issue={returned} onClose={() => setReturned(null)} />}
    </>
  );
}

/** The parts of a work order. What is needed, what is held and what was used stand beside each other and are never mixed. */
export function WorkParts({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { amount, cost } = useAmounts();
  const { data, error } = useWorkParts(workOrder.id);
  const [open, setOpen] = useState<{ what: 'need' | 'reserve'; part: WorkPartItem } | 'add' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const canSeeStock = isAllowedIn(account, 'ViewStock', workOrder.facilityId);
  const parts = data?.parts ?? [];
  const hasCosts = parts.some((part) => cost(part) !== null);
  const column = (key: 'needed' | 'reserved' | 'used') => ({
    key,
    header: t(`workParts.${key}`),
    width: proportional(1, { minWidth: AMOUNT_WIDTH }),
    renderCell: (part: Row) => <Text>{amount(part[key], part.unit)}</Text>,
  });
  return (
    <SettingsGroup title={t('workParts.title')} help={t('workParts.help')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && parts.length === 0 && <Text color="secondary">{t('workParts.none')}</Text>}
      {data && parts.length > 0 && (
        <RecordTable<Row>
          aria-label={t('workParts.title')}
          data={parts}
          idKey="partId"
          columns={[
            {
              key: 'name',
              header: t('parts.part'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ partId, sku, name }) => <PartName id={partId} sku={sku} name={name} isLinked={canSeeStock} />,
            },
            column('needed'),
            column('reserved'),
            column('used'),
            ...(canSeeStock ? [{
              key: 'available',
              header: t('stock.available'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: ({ available, unit }: Row) => <Text>{available === null ? '–' : amount(available, unit)}</Text>,
            }] : []),
            ...(hasCosts ? [{
              key: 'unitCost',
              header: t('parts.unitCost'),
              width: proportional(1, { minWidth: AMOUNT_WIDTH }),
              renderCell: (part: Row) => <Text>{cost(part) ?? '–'}</Text>,
            }] : []),
            ...(data.canPlan ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (part: Row) => (
                <MoreMenu
                  label={t('people.actionsFor', { name: partLabel(part) })}
                  items={[
                    { label: t('workParts.reserve'), onClick: () => setOpen({ what: 'reserve', part }) },
                    { label: t('workParts.change'), onClick: () => setOpen({ what: 'need', part }) },
                  ]}
                />
              ),
            }] : []),
          ]}
        />
      )}
      {data?.canPlan && <HStack><Button label={t('workParts.add')} onClick={() => setOpen('add')} /></HStack>}
      {data && data.reservations.length > 0 && (
        <VStack gap={2}>
          <Text weight="semibold">{t('stock.reservations')}</Text>
          <ReservationTable items={data.reservations} canRelease={data.canPlan} />
        </VStack>
      )}
      {canSeeStock && <Issued workOrderId={workOrder.id} />}
      {open === 'add' && <NeedDialog workOrderId={workOrder.id} parts={parts} edited={null} onClose={close} />}
      {open !== null && open !== 'add' && open.what === 'need' && (
        <NeedDialog workOrderId={workOrder.id} parts={parts} edited={open.part} onClose={close} />
      )}
      {open !== null && open !== 'add' && open.what === 'reserve' && <ReserveDialog workOrder={workOrder} part={open.part} onClose={close} />}
    </SettingsGroup>
  );
}

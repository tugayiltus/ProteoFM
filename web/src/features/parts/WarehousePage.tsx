import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ApiError } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { MovementList } from './MovementList';
import { ReservationTable } from './ReservationTable';
import { EntryDialog } from './StockDialogs';
import { StockList } from './StockList';
import { StockSource } from './StockSource';
import { BinDialog, WarehouseDialog } from './WarehousePlaceDialogs';
import { useAllWarehouses, useBins, useReservations, WAREHOUSES_ADDRESS, type BinItem, type WarehouseItem } from './parts';

const TABS = ['stock', 'movements', 'reservations', 'bins', 'source'] as const;
const NOT_FOUND = 404;

/** What work holds in this store. The store keeper hands it out from here, also without a right to open the work. */
function Reservations({ warehouse: { id, facilityId } }: { warehouse: WarehouseItem }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data, error } = useReservations(id, address.page);
  return (
    <ListFrame address={address} none={t('stock.noReservations')} error={error} data={data}>
      <ReservationTable items={data?.items ?? []} hasWork canRelease={isAllowedIn(account, 'ManageWorkOrders', facilityId)} />
    </ListFrame>
  );
}

function Bins({ id, canManage }: { id: string; canManage: boolean }) {
  const { t } = useTranslation();
  const { data, error } = useBins(id);
  const [open, setOpen] = useState<{ bin: BinItem | null } | null>(null);
  useFocusAfter(open !== null);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('warehouses.noBins')}</Text>}
      {data && data.length > 0 && (
        <List hasDividers aria-label={t('warehouses.tabs.bins')}>
          {data.map((bin) => (
            <ListItem
              key={bin.id}
              label={bin.code}
              endContent={(
                <HStack gap={2} vAlign="center">
                  {!bin.isActive && <Badge label={t('assets.inactive')} />}
                  {canManage && <Button label={t('warehouses.changeBin', { code: bin.code })} variant="ghost" onClick={() => setOpen({ bin })}>{t('departments.edit')}</Button>}
                </HStack>
              )}
            />
          ))}
        </List>
      )}
      {canManage && <HStack><Button label={t('warehouses.addBin')} onClick={() => setOpen({ bin: null })} /></HStack>}
      {open && <BinDialog warehouseId={id} bin={open.bin} onClose={() => setOpen(null)} />}
    </VStack>
  );
}

/** One store: its stock, its ledger, what is held for work, and its bins. */
export default function WarehousePage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { id = '' } = useParams();
  const address = useAddressFilter();
  const panelId = useId();
  const { data, error } = useAllWarehouses();
  const [open, setOpen] = useState<'edit' | 'receive' | 'count' | null>(null);
  const close = () => setOpen(null);
  const warehouse = data?.find((item) => item.id === id);
  const may = (permission: Parameters<typeof isAllowedIn>[1]) => warehouse !== undefined && isAllowedIn(account, permission, warehouse.facilityId);
  const tab = oneOf(TABS, address.text('tab')) ?? 'stock';
  return (
    <Page
      title={warehouse?.name ?? t('warehouses.warehouse')}
      actions={(
        <HStack gap={2} vAlign="center" wrap="wrap">
          {warehouse?.isActive && may('ReceiveStock') && <Button label={t('stock.receive')} variant="primary" onClick={() => setOpen('receive')} />}
          <MoreActions
            items={[
              warehouse?.isActive === true && may('CountStock') && { label: t('stock.count'), onClick: () => setOpen('count') },
              may('ManageParts') && { label: t('departments.edit'), onClick: () => setOpen('edit') },
              { label: t('warehouses.all'), href: WAREHOUSES_ADDRESS },
            ]}
          />
        </HStack>
      )}
    >
      <ProblemBanner error={error ?? (data && !warehouse ? new ApiError(NOT_FOUND, 'not_found') : null)} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {warehouse && (
        <>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text color="secondary">{`${warehouse.code}, ${warehouse.facilityName}`}</Text>
            {!warehouse.isActive && <Badge label={t('assets.inactive')} />}
          </HStack>
          <TabList
            role="tablist"
            aria-label={t('warehouses.sections')}
            value={tab}
            onChange={(value) => address.changeAll({ tab: value, kind: null })}
            hasDivider
          >
            {TABS.map((value) => <Tab key={value} value={value} label={t(`warehouses.tabs.${value}`)} panelId={panelId} />)}
          </TabList>
          <VStack id={panelId} role="tabpanel" aria-label={t(`warehouses.tabs.${tab}`)}>
            {tab === 'stock' && <StockList about="warehouse" id={id} />}
            {tab === 'movements' && <MovementList about="warehouse" id={id} />}
            {tab === 'reservations' && <Reservations warehouse={warehouse} />}
            {tab === 'bins' && <Bins id={id} canManage={may('ManageParts')} />}
            {tab === 'source' && <StockSource place={{ warehouseId: id }} mayManage={may('ManageParts')} mayCount={may('CountStock')} />}
          </VStack>
          {open === 'edit' && <WarehouseDialog warehouse={warehouse} onClose={close} />}
          {(open === 'receive' || open === 'count') && <EntryDialog what={open} warehouseId={id} onClose={close} />}
        </>
      )}
    </Page>
  );
}

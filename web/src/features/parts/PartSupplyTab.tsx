import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isAllowed, isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { askForPartAddress, orderAddress } from '../purchasing/purchasing';
import { useMoney } from '../purchasing/useMoney';
import { vendorAddress } from '../vendors/vendors';
import { TransferDialog } from './StockDialogs';
import { StockSource } from './StockSource';
import { binLabel, freeOf, partAddress, useAllWarehouses, useStock, warehouseAddress, warehouseOption, type PartItem, type StockItem, type WarehouseItem } from './parts';
import { usePartSupply, type PartStore, type PartSupply, type SupplyNeed, type SupplyOption } from './supply';
import { useAmounts } from './useAmounts';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const CELL_WIDTH = 120;

function Stores({ stores, part }: { stores: readonly PartStore[]; part: PartItem }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { dateTime } = useDates();
  const { data: tree } = useLocationTree();
  const quantity = (key: 'onHand' | 'reserved' | 'available') => ({
    key,
    header: t(`stock.${key}`),
    width: proportional(1, { minWidth: CELL_WIDTH }),
    renderCell: (store: PartStore) => <Text>{amount(store[key], part.unit)}</Text>,
  });
  return (
    <VStack gap={2}>
      <Heading level={2}>{t('partSupply.stores')}</Heading>
      {stores.length === 0 ? <Text>{t('partSupply.noStores')}</Text> : (
        <RecordTable<PartStore & Record<string, unknown>>
          aria-label={t('partSupply.stores')}
          data={stores.map((store) => ({ ...store }))}
          idKey="warehouseId"
          columns={[
            {
              key: 'name', header: t('warehouses.warehouse'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ warehouseId, name, facilityId, isActive }) => (
                <VStack gap={0.5}>
                  <Link href={warehouseAddress(warehouseId)}>{name}</Link>
                  <Text type="supporting" color="secondary">{tree?.find(({ id }) => id === facilityId)?.name}</Text>
                  {!isActive && <Text type="supporting">{t('assets.inactive')}</Text>}
                </VStack>
              ),
            },
            quantity('onHand'), quantity('reserved'), quantity('available'),
            {
              key: 'source', header: t('stockSources.title'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ source, lastReconciledAt }) => (source === null ? <Text>{t('stockSources.here')}</Text> : (
                <VStack gap={0.5}>
                  <Text>{source}</Text>
                  <Text type="supporting" color="secondary">
                    {lastReconciledAt === null ? t('stockSources.noList') : t('stockSources.lastList', { time: dateTime(lastReconciledAt) })}
                  </Text>
                </VStack>
              )),
            },
          ]}
        />
      )}
    </VStack>
  );
}

/** One button for each bin of the store where some of it is free. */
function TransferFrom({ option, part, target }: { option: SupplyOption; part: PartItem; target: string }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { data, error } = useStock({ partId: part.id, warehouseId: option.warehouseId ?? '' }, 1);
  const [line, setLine] = useState<StockItem | null>(null);
  useFocusAfter(line !== null);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.filter((item) => freeOf(item) > 0).map((item) => (
        <Button
          key={item.binId}
          label={t('partSupply.transferFrom', { bin: binLabel(item), amount: amount(freeOf(item), item.unit) })}
          onClick={() => setLine(item)}
        />
      ))}
      {line && (
        <TransferDialog
          line={line}
          to={{ warehouseId: target, quantity: Math.min(option.quantity, freeOf(line)) }}
          onClose={() => setLine(null)}
        />
      )}
    </>
  );
}

/** Why the person cannot take this way. The server only says that it is closed. */
function useObstacle(part: PartItem, target: WarehouseItem) {
  const { t } = useTranslation();
  const account = useSignedIn();
  return ({ way, facilityId }: SupplyOption) => {
    if (!target.isActive) {
      return t('partSupply.storeInactive');
    }
    if (way === 'Purchase') {
      return t(part.isActive ? 'partSupply.mayNotAsk' : 'partSupply.partInactive');
    }
    const isAllowed = isAllowedIn(account, 'TransferStock', target.facilityId) && facilityId !== null && isAllowedIn(account, 'TransferStock', facilityId);
    return t(isAllowed ? 'partSupply.keptElsewhere' : 'partSupply.mayNotTransfer');
  };
}

function Options({ need, part, target }: { need: SupplyNeed; part: PartItem; target: WarehouseItem }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const obstacleOf = useObstacle(part, target);
  if (need.missing === 0) {
    return <Text>{t('partSupply.enough', { store: target.name, amount: amount(need.available, part.unit) })}</Text>;
  }
  return (
    <VStack gap={4}>
      <Text>{t('partSupply.missing', { amount: amount(need.missing, part.unit), available: amount(need.available, part.unit) })}</Text>
      {need.options.map((option, index) => {
        const quantity = amount(option.quantity, part.unit);
        return (
          <VStack key={option.warehouseId ?? option.way} gap={2} hAlign="start">
            <Heading level={3}>
              {option.way === 'Transfer'
                ? t('partSupply.transfer', { number: index + 1, amount: quantity, store: option.warehouseName })
                : t('partSupply.purchase', { number: index + 1, amount: quantity })}
            </Heading>
            {!option.isAllowed && <Text>{obstacleOf(option)}</Text>}
            {option.isAllowed && option.way === 'Transfer' && <TransferFrom option={option} part={part} target={target.id} />}
            {option.isAllowed && option.way === 'Purchase' && (
              <Link href={askForPartAddress({ partId: part.id, facilityId: target.facilityId, quantity: option.quantity })}>
                {t('partSupply.ask')}
              </Link>
            )}
          </VStack>
        );
      })}
    </VStack>
  );
}

function Origin({ supply: { vendors, lastPurchase, seesPurchases }, part }: { supply: PartSupply; part: PartItem }) {
  const { t } = useTranslation();
  const { amount } = useAmounts();
  const { day } = useDates();
  const { unitPrice } = useMoney();
  const purchaseText = () => t(seesPurchases ? 'partSupply.neverBought' : 'partSupply.mayNotSeePurchases');
  return (
    <>
      <VStack gap={2}>
        <Heading level={2}>{t('partSupply.vendors')}</Heading>
        {vendors === null && <Text>{t('partSupply.mayNotSeeVendors')}</Text>}
        {vendors?.length === 0 && <Text>{t('partSupply.noVendors')}</Text>}
        {vendors?.map(({ id, name }) => <Link key={id} href={vendorAddress(id)}>{name}</Link>)}
      </VStack>
      <VStack gap={2}>
        <Heading level={2}>{t('partSupply.lastPurchase')}</Heading>
        {lastPurchase === null ? <Text>{purchaseText()}</Text> : (
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('partSupply.order')}>
              <Link href={orderAddress(lastPurchase.orderId)}>{lastPurchase.orderNumber}</Link>
            </MetadataListItem>
            <MetadataListItem label={t('partSupply.vendor')}>
              {vendors === null ? lastPurchase.vendor.name : <Link href={vendorAddress(lastPurchase.vendor.id)}>{lastPurchase.vendor.name}</Link>}
            </MetadataListItem>
            <MetadataListItem label={t('partSupply.arrived')}>{day(lastPurchase.receivedAt)}</MetadataListItem>
            <MetadataListItem label={t('stock.quantity')}>{amount(lastPurchase.quantity, part.unit)}</MetadataListItem>
            <MetadataListItem label={t('partSupply.price')}>
              {lastPurchase.unitPrice === null || lastPurchase.currency === null
                ? t('partSupply.mayNotSeePrice')
                : unitPrice(lastPurchase.unitPrice, lastPurchase.currency)}
            </MetadataListItem>
          </MetadataList>
        )}
      </VStack>
    </>
  );
}

function LastMovements({ supply: { movements }, part }: { supply: PartSupply; part: PartItem }) {
  const { t } = useTranslation();
  const { change } = useAmounts();
  const { dateTime } = useDates();
  return (
    <VStack gap={2} hAlign="stretch">
      <Heading level={2}>{t('partSupply.movements')}</Heading>
      {movements.length === 0 ? <Text>{t('stock.noMovements')}</Text> : (
        <RecordTable<PartSupply['movements'][number] & Record<string, unknown>>
          aria-label={t('partSupply.movements')}
          data={movements.map((movement) => ({ ...movement }))}
          idKey="id"
          columns={[
            {
              key: 'movedAt', header: t('stock.when'), width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: ({ movedAt }) => <Text>{dateTime(movedAt)}</Text>,
            },
            {
              key: 'kind', header: t('stock.kind'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`stock.kinds.${kind}`)}</Text>,
            },
            {
              key: 'warehouseName', header: t('warehouses.bin'), width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: (movement) => <Text>{binLabel(movement)}</Text>,
            },
            {
              key: 'quantity', header: t('stock.quantity'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ quantity }) => <Text>{change(quantity, part.unit)}</Text>,
            },
          ]}
        />
      )}
      <Link href={`${partAddress(part.id)}?tab=movements`}>{t('partSupply.allMovements')}</Link>
    </VStack>
  );
}

/** Where a part lies, where it came from, and how a store that misses some gets it. The need stands in the address. */
export function PartSupplyTab({ part }: { part: PartItem }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const warehouses = useAllWarehouses();
  const store = address.id('store');
  const quantity = address.text('quantity') ? Number(address.text('quantity')) : null;
  const target = warehouses.data?.find(({ id }) => id === store);
  const asked = store && quantity !== null && quantity > 0 ? { warehouseId: store, quantity } : null;
  const { data, error } = usePartSupply(part.id, asked);
  const isWrong = (quantity !== null && !(quantity > 0)) || (error instanceof ApiError && 'quantity' in error.fields);
  const need = data?.need?.warehouseId === store && data.need.quantity === quantity ? data.need : null;
  return (
    <VStack gap={6}>
      <SettingsGroup title={t('partSupply.need')} help={t('partSupply.needHelp')}>
        <ProblemBanner error={warehouses.error} />
        <Selector
          label={t('partSupply.store')}
          value={target ? target.id : null}
          placeholder={t('partSupply.chooseStore')}
          options={(warehouses.data ?? []).filter(({ id, isActive }) => isActive || id === store).map(warehouseOption)}
          onChange={(id) => address.change('store', id)}
          hasClear
          hasSearch
        />
        <NumberInput
          label={t('partSupply.quantity')}
          value={quantity}
          units={t(`parts.unitShort.${part.unit}`)}
          onChange={(next: number | null | undefined) => address.change('quantity', next?.toString() ?? null)}
          isOptional
          hasClear
          {...(isWrong && { status: { type: 'error' as const, message: t('fieldError.stock_quantity') } })}
        />
        {asked && target && need && !error && <Options need={need} part={part} target={target} />}
      </SettingsGroup>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <Stores stores={data.stores} part={part} />
          <StockSource place={{ partId: part.id }} mayManage={isAllowed(account, 'ManageParts')} mayCount={isAllowedSomewhere(account, 'CountStock')} />
          <Origin supply={data} part={part} />
          <LastMovements supply={data} part={part} />
        </>
      )}
    </VStack>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { CostTotals } from '../costs/CostTotals';
import { COSTS_ADDRESS } from '../costs/costs';
import { metersOfAssetAddress, useMeters } from '../meters/meters';
import { useAmounts } from '../meters/useAmounts';
import { AssetEventTable } from './AssetEventTable';
import { BackInUseDialog } from './BackInUseDialog';
import { DepreciationForm } from './DepreciationForm';
import { NewEventDialog } from './NewEventDialog';
import { TransferDialog } from './TransferDialog';
import { useAssetEvents } from './assetEvents';
import type { AssetDetails } from './assets';
import { TRANSFERS_ADDRESS } from './transfers';

/** How much the asset was used: the present values of its meters. */
function Use({ id }: { id: string }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const { data, error } = useMeters({ search: '', site: null, asset: id, isOverdue: false, page: 1 });
  return (
    <SettingsGroup title={t('assetLife.use')} help={t('assetLife.useHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('assetLife.noMeters')}</Text>}
      {data && data.items.length > 0 && (
        <MetadataList label={HALF_FOR_LABELS}>
          {data.items.map(({ id: meterId, name, unit, present }) => (
            <MetadataListItem key={meterId} label={name}>{present ? amount(present.value, unit) : t('meters.noReading')}</MetadataListItem>
          ))}
        </MetadataList>
      )}
      <HStack><Link href={metersOfAssetAddress(id)}>{t('meters.ofAsset')}</Link></HStack>
    </SettingsGroup>
  );
}

/** The life of an asset from its purchase to its retirement, with what it has cost and a plan of its value. */
export function AssetLife({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const [open, setOpen] = useState<'event' | 'return' | 'move' | null>(null);
  const { data, error } = useAssetEvents(asset.id, address.page);
  const { id, facilityId, isActive, isSample } = asset;
  const canChange = !isSample && isAllowedIn(account, 'ManageAssets', facilityId);
  const seesCosts = isAllowedIn(account, 'ViewStockCosts', facilityId);
  const close = () => setOpen(null);
  return (
    <VStack gap={6}>
      <Text color="secondary">{t('assetLife.help')}</Text>
      {canChange && (
        <HStack gap={2} wrap="wrap">
          <Button label={t('assetLife.add')} onClick={() => setOpen('event')} />
          {isActive
            ? <Button label={t('transfers.ask')} onClick={() => setOpen('move')} />
            : <Button label={t('assetLife.putBack')} onClick={() => setOpen('return')} />}
        </HStack>
      )}
      <HStack><Link href={`${TRANSFERS_ADDRESS}?asset=${id}`}>{t('transfers.title')}</Link></HStack>
      <ListFrame address={address} none={t('assetLife.none')} error={error} data={data}>
        <AssetEventTable events={data?.items ?? []} />
      </ListFrame>
      <Use id={id} />
      {seesCosts && (
        <SettingsGroup title={t('assetLife.spending')} help={t('assetLife.spendingHelp')}>
          <CostTotals filter={{ assetId: id }} />
          <HStack><Link href={`${COSTS_ADDRESS}?asset=${id}`}>{t('assetLife.allCosts')}</Link></HStack>
        </SettingsGroup>
      )}
      {seesCosts && <DepreciationForm asset={asset} />}
      {open === 'event' && <NewEventDialog asset={asset} onClose={close} />}
      {open === 'move' && <TransferDialog asset={asset} onClose={close} />}
      {open === 'return' && <BackInUseDialog asset={asset} onClose={close} />}
    </VStack>
  );
}

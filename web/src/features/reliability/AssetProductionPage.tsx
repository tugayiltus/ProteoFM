import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, type AssetDetails } from '../assets/assets';
import { useAmounts as useUnitAmounts } from '../meters/useAmounts';
import { useAmounts } from '../reports/useAmounts';
import { Effectiveness } from './Effectiveness';
import { ProductionDialog } from './ProductionDialog';
import { WithdrawDialog } from './WithdrawDialog';
import { useProductionRecords, type ProductionRecord } from './production';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TIME_WIDTH = 220;
const CELL_WIDTH = 130;
const ACTIONS_WIDTH = 90;

function Records({ asset, page }: { asset: AssetDetails; page: ReturnType<typeof useAddressFilter> }) {
  const { id, timeZone } = asset;
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { hoursOf } = useAmounts();
  const amount = useUnitAmounts();
  const account = useSignedIn();
  const { data, error } = useProductionRecords(id, page.page);
  const [open, setOpen] = useState<ProductionRecord | 'add' | null>(null);
  const close = () => setOpen(null);
  // A withdrawn record has no menu any more, so the focus cannot go back to it.
  useFocusAfter(open !== null);
  const canManage = !asset.isSample && isAllowedIn(account, 'ManageAssets', asset.facilityId);
  const spanOf = ({ startedAt, endedAt }: ProductionRecord) => (
    t('intervals.span', { from: dateTimeIn(timeZone, startedAt), to: dateTimeIn(timeZone, endedAt) })
  );
  const known = (value: number | null, write: (value: number) => string) => (
    value === null ? <Text color="secondary">{t('production.unknown')}</Text> : write(value)
  );
  const cell = { width: proportional(1, { minWidth: CELL_WIDTH }) };
  return (
    <VStack gap={4}>
      <HStack gap={3} hAlign="between" vAlign="center" wrap="wrap">
        <Heading level={3} accessibilityLevel={2}>{t('production.records')}</Heading>
        {canManage && asset.isActive && <Button variant="primary" label={t('production.add')} onClick={() => setOpen('add')} />}
      </HStack>
      <Text type="supporting" color="secondary">{t('workOrders.dueHelp', { zone: timeZone })}</Text>
      <ListFrame address={page} none={t('production.none')} error={error} data={data}>
        <RecordTable<ProductionRecord & Record<string, unknown>>
          aria-label={t('production.records')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'startedAt', header: t('intervals.looked'), width: proportional(2, { minWidth: TIME_WIDTH }),
              renderCell: (record) => (
                <VStack gap={1}>
                  <Text>{spanOf(record)}</Text>
                  {record.withdrawnAt && <HStack><Badge label={t('production.withdrawn')} /></HStack>}
                  {record.withdrawalReason && <Text type="supporting" color="secondary">{record.withdrawalReason}</Text>}
                </VStack>
              ),
            },
            { key: 'plannedMinutes', header: t('production.plannedTime'), ...cell, renderCell: ({ plannedMinutes }) => known(plannedMinutes, hoursOf) },
            { key: 'produced', header: t('production.produced'), ...cell, renderCell: ({ produced, unit }) => known(produced, (value) => amount(value, unit)) },
            { key: 'good', header: t('production.good'), ...cell, renderCell: ({ good, unit }) => known(good, (value) => amount(value, unit)) },
            {
              key: 'idealPerHour', header: t('production.ideal'), ...cell,
              renderCell: ({ idealPerHour, unit }) => known(idealPerHour, (value) => amount(value, unit)),
            },
            ...(canManage ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (record: ProductionRecord) => (record.withdrawnAt ? '–' : (
                <MoreMenu
                  label={t('people.actionsFor', { name: spanOf(record) })}
                  items={[{ label: t('production.withdraw'), onClick: () => setOpen(record) }]}
                />
              )),
            }] : []),
          ]}
        />
      </ListFrame>
      {open === 'add' && <ProductionDialog assetId={id} assetName={sampleName(t, asset)} timeZone={timeZone} onClose={close} />}
      {open !== null && open !== 'add' && <WithdrawDialog record={open} name={spanOf(open)} onClose={close} />}
    </VStack>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  return (
    <Page title={t('production.titleOf', { asset: sampleName(t, asset) })} actions={<Link href={assetAddress(asset.id)}>{t('reliability.backToAsset')}</Link>}>
      <VStack gap={6}>
        {isAllowedIn(account, 'ViewReports', asset.facilityId)
          ? <Effectiveness assetId={asset.id} timeZone={asset.timeZone} address={address} />
          : <Text color="secondary">{t('production.noReports')}</Text>}
        <Records asset={asset} page={address} />
      </VStack>
    </Page>
  );
}

/** What an asset made, and how effective it was. Figures appear only when time, amount and quality are all known. */
export default function AssetProductionPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}

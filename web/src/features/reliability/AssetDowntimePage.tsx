import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { OperatingState } from '../assets/OperatingState';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, type AssetDetails } from '../assets/assets';
import { PeriodFilter } from '../reports/PeriodFilter';
import { periodOf } from '../reports/period';
import { useStatusName } from '../workOrders/useStatusName';
import { workOrderAddress } from '../workOrders/workOrders';
import { ConditionChart } from './ConditionChart';
import { DowntimeDialog } from './DowntimeDialog';
import { DowntimeHistoryDialog } from './DowntimeHistoryDialog';
import { EndDowntimeDialog } from './EndDowntimeDialog';
import { Figures } from './Figures';
import { useAssetReliability, useDowntimes, type DowntimeItem } from './reliability';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 160;
const END_WIDTH = 205;
const TEXT_WIDTH = 220;
const ACTIONS_WIDTH = 90;

type Row = DowntimeItem & Record<string, unknown>;
type Open = { what: 'record' } | { what: 'end' | 'correct' | 'details'; item: DowntimeItem } | null;

function Downtimes({ asset }: { asset: AssetDetails }) {
  const { timeZone } = asset;
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { dateTimeIn } = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const { data, error } = useDowntimes(asset.id, address.page);
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const name = sampleName(t, asset);
  const time = (instant: string) => dateTimeIn(timeZone, instant);
  const canRecord = !asset.isSample && isAllowedIn(account, 'ViewWorkOrders', asset.facilityId);
  const canCorrect = !asset.isSample && isAllowedIn(account, 'ManageAssets', asset.facilityId);
  const actions = (item: DowntimeItem) => [
    { label: t('reliability.details'), onClick: () => setOpen({ what: 'details', item }) },
    ...(canRecord && item.values.endedAt === null ? [{ label: t('reliability.end'), onClick: () => setOpen({ what: 'end', item }) }] : []),
    ...(canCorrect ? [{ label: t('reliability.correct'), onClick: () => setOpen({ what: 'correct', item }) }] : []),
  ];
  return (
    <VStack gap={4}>
      <HStack gap={3} hAlign="between" vAlign="center" wrap="wrap">
        <Heading level={3} accessibilityLevel={2}>{t('reliability.downtimes')}</Heading>
        {canRecord && asset.isActive && (
          <Button label={t('reliability.record')} variant="primary" onClick={() => setOpen({ what: 'record' })} />
        )}
      </HStack>
      <ListFrame address={address} none={t('reliability.none')} error={error} data={data}>
        <RecordTable<Row>
          aria-label={t('reliability.downtimes')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'startedAt', header: t('fieldWork.startedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ values }) => time(values.startedAt),
            },
            {
              key: 'endedAt', header: t('fieldWork.endedAt'), width: proportional(1, { minWidth: END_WIDTH }),
              renderCell: ({ values }) => (values.endedAt ? time(values.endedAt) : <Badge variant="warning" label={t('reliability.goingOn')} />),
            },
            {
              key: 'kind', header: t('reliability.kind'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ values, isCorrected, machine }) => (
                <VStack gap={1}>
                  <Text>{t(values.isPlanned ? 'reliability.PlannedStop' : 'reliability.UnplannedStop')}</Text>
                  {machine && <HStack><Badge label={t('machines.openedByMachine')} /></HStack>}
                  {isCorrected && <HStack><Badge label={t('reliability.corrected')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'reason', header: t('reliability.reason'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ values: { reason, failureMode } }) => (
                <VStack gap={0}>
                  <Text>{reason}</Text>
                  {failureMode && <Text type="supporting" color="secondary">{failureMode.name}</Text>}
                </VStack>
              ),
            },
            {
              key: 'work', header: t('reliability.work'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ values: { work } }) => (work ? (
                <VStack gap={0}>
                  <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link>
                  <Text type="supporting" color="secondary">{statusName(work.status)}</Text>
                </VStack>
              ) : '–'),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => <MoreMenu label={t('people.actionsFor', { name: time(item.values.startedAt) })} items={actions(item)} />,
            },
          ]}
        />
      </ListFrame>
      {open?.what === 'record' && <DowntimeDialog asset={{ id: asset.id, name }} timeZone={timeZone} downtime={null} onClose={close} />}
      {open?.what === 'correct' && <DowntimeDialog asset={{ id: asset.id, name }} timeZone={timeZone} downtime={open.item} onClose={close} />}
      {open?.what === 'end' && <EndDowntimeDialog assetName={name} timeZone={timeZone} downtime={open.item} onClose={close} />}
      {open?.what === 'details' && <DowntimeHistoryDialog assetName={name} timeZone={timeZone} downtime={open.item} onClose={close} />}
    </VStack>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const period = periodOf(address.text);
  const { data, error } = useAssetReliability(asset.id, period);
  return (
    <Page
      title={t('reliability.title', { name: sampleName(t, asset) })}
      actions={<Link href={assetAddress(asset.id)}>{t('reliability.backToAsset')}</Link>}
    >
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('assets.operatingStatus')}><OperatingState asset={asset} /></MetadataListItem>
      </MetadataList>
      <VStack gap={4}>
        <Heading level={3} accessibilityLevel={2}>{t('reliability.figures')}</Heading>
        <HStack gap={3} wrap="wrap" vAlign="end"><PeriodFilter address={address} period={period} /></HStack>
        <ProblemBanner error={error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data && <Figures figures={data.figures} />}
      </VStack>
      {data && (
        <VStack gap={4}>
          <Heading level={3} accessibilityLevel={2}>{t('reliability.chart')}</Heading>
          <ConditionChart stretches={data.stretches} timeZone={data.figures.timeZone} />
        </VStack>
      )}
      <Downtimes asset={asset} />
    </Page>
  );
}

/** When one asset stood still, and what that says about it. */
export default function AssetDowntimePage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}

import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { SiteFilter } from '../reports/SiteFilter';
import { AcceptTransferDialog } from './AcceptTransferDialog';
import { CloseTransferDialog } from './CloseTransferDialog';
import { assetAddress, oneOf } from './assets';
import { TRANSFER_STATUSES, useAssetTransfers, type AssetTransferItem } from './transfers';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const TEXT_WIDTH = 220;

const BADGES = { Requested: 'warning', Completed: 'success', Refused: 'error', Cancelled: 'neutral' } as const;

interface Chosen { transfer: AssetTransferItem; step: 'from' | 'to' | 'refuse' | 'cancel' }

function Progress({ transfer }: { transfer: AssetTransferItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { status, fromFacilityName, toFacilityName, fromAcceptedAt, fromAcceptedBy, toAcceptedAt, toAcceptedBy, closedAt, closedBy, closeReason } = transfer;
  const sites = [
    { key: 'from', site: fromFacilityName, at: fromAcceptedAt, by: fromAcceptedBy },
    { key: 'to', site: toFacilityName, at: toAcceptedAt, by: toAcceptedBy },
  ];
  return (
    <VStack gap={1}>
      <HStack><Badge variant={BADGES[status]} label={t(`transfers.statuses.${status}`)} /></HStack>
      {sites.map(({ key, site, at, by }) => (at !== null
        ? <Text key={key}>{[t('transfers.acceptedBy', { site }), by, dateTime(at)].filter(Boolean).join(' · ')}</Text>
        : status === 'Requested' && <Text key={key} color="secondary">{t('transfers.waiting', { site })}</Text>))}
      {closeReason !== null && closedAt !== null && (
        <Text color="secondary">{[closeReason, closedBy, dateTime(closedAt)].filter(Boolean).join(' · ')}</Text>
      )}
    </VStack>
  );
}

function Steps({ transfer, onChoose }: { transfer: AssetTransferItem; onChoose: (chosen: Chosen) => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { assetName, fromFacilityId, toFacilityId, fromFacilityName, toFacilityName, fromAcceptedAt, toAcceptedAt, status } = transfer;
  const isOld = isAllowedIn(account, 'ManageAssets', fromFacilityId);
  const isNew = isAllowedIn(account, 'ManageAssets', toFacilityId);
  const steps = status !== 'Requested' ? [] : [
    { step: 'from' as const, isShown: isOld && fromAcceptedAt === null, label: t('transfers.acceptOne', { name: assetName, site: fromFacilityName }), text: t('transfers.acceptFor', { site: fromFacilityName }) },
    { step: 'to' as const, isShown: isNew && toAcceptedAt === null, label: t('transfers.acceptOne', { name: assetName, site: toFacilityName }), text: t('transfers.acceptFor', { site: toFacilityName }) },
    { step: 'refuse' as const, isShown: isOld || isNew, label: t('transfers.refuseOne', { name: assetName }), text: t('rowActions.refuse') },
    { step: 'cancel' as const, isShown: isOld, label: t('transfers.cancelOne', { name: assetName }), text: t('rowActions.cancel') },
  ];
  return (
    <VStack gap={2}>
      {steps.filter(({ isShown }) => isShown).map(({ step, label, text }) => (
        <Button key={step} label={label} size="sm" onClick={() => onChoose({ transfer, step })}>{text}</Button>
      ))}
    </VStack>
  );
}

/** The moves of assets between two sites. */
export default function TransfersPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const [chosen, setChosen] = useState<Chosen | null>(null);
  const status = oneOf(TRANSFER_STATUSES, address.text('status'));
  const asset = address.id('asset');
  const { data, error } = useAssetTransfers({ site: address.id('site'), asset, status, page: address.page });
  const close = () => setChosen(null);
  return (
    <Page title={t('transfers.title')} actions={<Link href="/assets">{t('assets.all')}</Link>}>
      <Text color="secondary">{t('transfers.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewAssets']} />
            <Selector
              label={t('locations.state')}
              value={status}
              placeholder={t('transfers.anyStatus')}
              options={TRANSFER_STATUSES.map((value) => ({ value, label: t(`transfers.statuses.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            {asset && <Button label={t('maintenance.allAssets')} onClick={() => address.change('asset', null)} />}
          </>
        )}
        none={t('transfers.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<AssetTransferItem & Record<string, unknown>>
          aria-label={t('transfers.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'assetName',
              header: t('assets.asset'),
              width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: ({ assetId, assetName, assetCode, reason }) => (
                <VStack gap={1}>
                  <Link href={assetAddress(assetId)}>{assetName}</Link>
                  <Text color="secondary">{assetCode}</Text>
                  <Text>{reason}</Text>
                </VStack>
              ),
            },
            {
              key: 'toFacilityName',
              header: t('transfers.way'),
              width: proportional(1, { minWidth: NAME_WIDTH }),
              renderCell: ({ fromFacilityName, toFacilityName }) => (
                <Text>{t('transfers.fromTo', { from: fromFacilityName, to: toFacilityName })}</Text>
              ),
            },
            {
              key: 'status',
              header: t('locations.state'),
              width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: (transfer) => <Progress transfer={transfer} />,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (transfer) => <Steps transfer={transfer} onChoose={setChosen} />,
            },
          ]}
        />
      </ListFrame>
      {chosen && (chosen.step === 'refuse' || chosen.step === 'cancel'
        ? <CloseTransferDialog transfer={chosen.transfer} step={chosen.step} onClose={close} />
        : <AcceptTransferDialog transfer={chosen.transfer} isNewSite={chosen.step === 'to'} onClose={close} />)}
    </Page>
  );
}

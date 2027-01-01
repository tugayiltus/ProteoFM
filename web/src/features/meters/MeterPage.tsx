import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { MeterSeries } from '../channels/MeterSeries';
import { MeterHistory } from './MeterHistory';
import { MeterRules, WorkLink } from './MeterRules';
import { RecordDialog, ResetDialog } from './ReadingDialogs';
import { editMeterAddress, METERS_ADDRESS, useMeter, type MeterDetails } from './meters';
import { useAmounts } from './useAmounts';

function Details({ details, canManage }: { details: MeterDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const [open, setOpen] = useState<'record' | 'reset' | null>(null);
  const { meter, intervalDays, readingWork } = details;
  const { asset, kind, unit, isActive, present, nextReadingAt, isOverdue } = meter;
  return (
    <VStack gap={6}>
      {isActive && (
        <HStack gap={2} wrap="wrap">
          <Button label={t('meters.record')} variant="primary" onClick={() => setOpen('record')} />
          {canManage && kind === 'Counter' && present && <Button label={t('meters.reset')} onClick={() => setOpen('reset')} />}
        </HStack>
      )}
      <MetadataList label={HALF_FOR_LABELS}>
        {!isActive && <MetadataListItem label={t('locations.state')}><Badge label={t('locations.inactive')} /></MetadataListItem>}
        <MetadataListItem label={t('requests.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
        <MetadataListItem label={t('locations.kind')}>{t(`meters.kind.${kind}`)}</MetadataListItem>
        <MetadataListItem label={t('meters.present')}>
          {present ? `${amount(present.value, unit)}, ${dateTime(present.observedAt)}` : t('meters.noReading')}
        </MetadataListItem>
        <MetadataListItem label={t('meters.interval')}>{t('meters.everyDays', { count: intervalDays })}</MetadataListItem>
        <MetadataListItem label={t('meters.next')}>
          <HStack gap={1} wrap="wrap">
            <Text>{dateTime(nextReadingAt)}</Text>
            {isOverdue && <Badge variant="error" label={t('workMeasure.Overdue')} />}
          </HStack>
        </MetadataListItem>
        {readingWork && <MetadataListItem label={t('meters.readingWork')}><WorkLink work={readingWork} /></MetadataListItem>}
      </MetadataList>
      <MeterRules meter={details} canManage={canManage} />
      <MeterSeries meterId={meter.id} />
      <MeterHistory meter={details} canManage={canManage} />
      {open === 'record' && <RecordDialog meter={details} onClose={() => setOpen(null)} />}
      {open === 'reset' && <ResetDialog meter={details} onClose={() => setOpen(null)} />}
    </VStack>
  );
}

/** One meter: its present value, its rules, and everything that was ever read. */
export default function MeterPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const account = useSignedIn();
  const { data, error } = useMeter(id);
  const canManage = data !== undefined && isAllowedIn(account, 'ManageWorkOrders', data.meter.facilityId);
  return (
    <Page
      title={data?.meter.name ?? t('meters.meter')}
      actions={(
        <>
          {canManage && <Button label={t('departments.edit')} href={editMeterAddress(id)} />}
          <Link href={METERS_ADDRESS}>{t('meters.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} details={data} canManage={canManage} />}
    </Page>
  );
}

import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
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
import { InsightNotes } from '../insights/InsightNotes';
import { WorkLink } from '../meters/MeterRules';
import { ReadingEntry } from '../meters/ReadingDialogs';
import { useAmounts } from '../meters/useAmounts';
import { MeasurementAlarms } from './MeasurementAlarms';
import { MeasurementCourse } from './MeasurementCourse';
import { MeasurementLimits } from './MeasurementLimits';
import { MeasurementReadings } from './MeasurementReadings';
import { PlaceLink } from './MeasurementTable';
import { editMeasurementAddress, MEASUREMENTS_ADDRESS, useMeasurement, useMeasurementChanges, type MeasurementDetails } from './measurements';
import { useLimitText } from './useLimitText';

/** Writes down a value. It can belong to the work that asked for it, or to the work that an alarm made. */
function RecordDialog({ details: { measurement, readingWork, alarm }, onClose }: { details: MeasurementDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const { record, refresh } = useMeasurementChanges(measurement.id);
  return (
    <ReadingEntry
      subject={measurement}
      work={[readingWork, alarm?.work ?? null].filter((work) => work !== null)}
      workHelp={t('measurements.duringWorkHelp')}
      valueHelp={t('measurements.valueHelp', { count: measurement.decimals })}
      record={(reading) => record({ ...reading, origin: null, externalId: null })}
      onReload={() => void refresh()}
      onClose={onClose}
    />
  );
}

function Details({ details, canManage }: { details: MeasurementDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const limitText = useLimitText();
  const [isOpen, setIsOpen] = useState(false);
  const { measurement, intervalDays, readingWork, device, limit, alarm } = details;
  const { asset, location, kind, unit, team, isActive, present, nextReadingAt, isOverdue, waitingReadings } = measurement;
  return (
    <VStack gap={6}>
      {waitingReadings > 0 && (
        <Banner
          status="info"
          title={t('measurements.waitingCount', { count: waitingReadings })}
          description={t('measurements.waitingHelp')}
        />
      )}
      {isActive && <HStack><Button label={t('meters.record')} variant="primary" onClick={() => setIsOpen(true)} /></HStack>}
      <MetadataList label={HALF_FOR_LABELS}>
        {!isActive && <MetadataListItem label={t('locations.state')}><Badge label={t('locations.inactive')} /></MetadataListItem>}
        {alarm && (
          <MetadataListItem label={t('measurements.alarm')}>
            <VStack gap={1}>
              <HStack gap={1} wrap="wrap">
                <Badge variant="error" label={t('measurements.stillOpen')} />
                <Text>{`${amount(alarm.value, unit)}, ${t('measurements.since', { at: dateTime(alarm.startedAt) })}`}</Text>
              </HStack>
              {alarm.work && <WorkLink work={alarm.work} />}
            </VStack>
          </MetadataListItem>
        )}
        <MetadataListItem label={t('meters.present')}>
          {present ? `${amount(present.value, unit)}, ${dateTime(present.observedAt)}` : t('meters.noReading')}
        </MetadataListItem>
        <MetadataListItem label={t('measurements.outsideWhen')}>
          {limit ? limitText(limit, unit) : t('measurements.noLimits')}
        </MetadataListItem>
        <MetadataListItem label={t('meters.next')}>
          <HStack gap={1} wrap="wrap">
            <Text>{dateTime(nextReadingAt)}</Text>
            {isOverdue && <Badge variant="error" label={t('workMeasure.Overdue')} />}
          </HStack>
        </MetadataListItem>
        {readingWork && <MetadataListItem label={t('meters.readingWork')}><WorkLink work={readingWork} /></MetadataListItem>}
        <MetadataListItem label={t('measurements.place')}><PlaceLink asset={asset} location={location} /></MetadataListItem>
        <MetadataListItem label={t('measurements.kind')}>{kind}</MetadataListItem>
        {device && (
          <MetadataListItem label={t('measurements.device')}><Link href={assetAddress(device.id)}>{sampleName(t, device)}</Link></MetadataListItem>
        )}
        <MetadataListItem label={t('meters.interval')}>{t('meters.everyDays', { count: intervalDays })}</MetadataListItem>
        <MetadataListItem label={t('approvals.team')}>{team.name}</MetadataListItem>
      </MetadataList>
      <MeasurementCourse details={details} />
      <MeterSeries meterId={measurement.id} />
      <InsightNotes source={{ meterId: measurement.id }} />
      <MeasurementReadings measurement={measurement} canManage={canManage} />
      <MeasurementAlarms measurement={measurement} />
      <MeasurementLimits details={details} canManage={canManage} />
      {isOpen && <RecordDialog details={details} onClose={() => setIsOpen(false)} />}
    </VStack>
  );
}

/** One measurement: its present value, its alarm, its limits, and everything that was ever read. */
export default function MeasurementPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const account = useSignedIn();
  const { data, error } = useMeasurement(id);
  const canManage = data !== undefined && isAllowedIn(account, 'ManageWorkOrders', data.measurement.facilityId);
  return (
    <Page
      title={data?.measurement.name ?? t('measurements.measurement')}
      actions={(
        <>
          {canManage && <Button label={t('departments.edit')} href={editMeasurementAddress(id)} />}
          <Link href={MEASUREMENTS_ADDRESS}>{t('measurements.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} details={data} canManage={canManage} />}
    </Page>
  );
}

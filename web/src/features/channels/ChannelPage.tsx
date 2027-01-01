import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { PlaceLink } from '../measurements/MeasurementTable';
import { ChannelChoices } from './ChannelChoices';
import { ChannelSamples } from './ChannelSamples';
import { ChannelState } from './ChannelState';
import { ConnectionEvents } from './ConnectionEvents';
import { ConnectionTest } from './ConnectionTest';
import { SampleCheck } from './SampleCheck';
import { SensorPlacements } from './SensorPlacements';
import { addressOfMeter, CHANNELS_ADDRESS, editChannelAddress, moveAddress, removalOf, useChannel, type ChannelDetails } from './channels';
import { useSpans } from './spans';

function Details({ details, canManage }: { details: ChannelDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const span = useSpans();
  const { channel, needsReset } = details;
  const { meter, quantity, unit, source, sourceSystem, key, expectedSeconds, isSubmeter, counts, lastSampleAt } = channel;
  const removedAt = removalOf(details);
  return (
    <VStack gap={6}>
      {removedAt && (
        <Banner
          status="info"
          title={t('channels.removedOn', { time: dateTime(removedAt) })}
          description={t('channels.removedHelp')}
          endContent={canManage && <Link href={moveAddress(channel.id)}>{t('channels.move')}</Link>}
        />
      )}
      {needsReset && (
        <Banner
          status="warning"
          title={t('channels.needsReset')}
          description={t('channels.needsResetHelp')}
          endContent={canManage && <Link href={addressOfMeter(meter)}>{t('channels.toMeter')}</Link>}
        />
      )}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.state')}><ChannelState channel={channel} /></MetadataListItem>
        <MetadataListItem label={t('meters.meter')}><Link href={addressOfMeter(meter)}>{meter.name}</Link></MetadataListItem>
        <MetadataListItem label={t('channels.counting')}>
          {[t(counts ? 'channels.counts' : 'channels.compares'), ...(isSubmeter ? [t('channels.submeter')] : [])].join(', ')}
        </MetadataListItem>
        <MetadataListItem label={t('measurements.place')}><PlaceLink asset={meter.asset} location={meter.location} /></MetadataListItem>
        <MetadataListItem label={t('channels.quantity')}>{`${t(`channels.quantities.${quantity}`)}, ${unit}`}</MetadataListItem>
        <MetadataListItem label={t('channels.source')}>{t(`channels.sources.${source}`)}</MetadataListItem>
        {sourceSystem && <MetadataListItem label={t('channels.system')}>{sourceSystem}</MetadataListItem>}
        {key && <MetadataListItem label={t('channels.key')}>{key}</MetadataListItem>}
        {expectedSeconds !== null && <MetadataListItem label={t('channels.every')}>{span(expectedSeconds)}</MetadataListItem>}
        {source !== 'Manual' && (
          <MetadataListItem label={t('channels.lastValue')}>{lastSampleAt ? dateTime(lastSampleAt) : t('channels.noValue')}</MetadataListItem>
        )}
      </MetadataList>
      <ChannelChoices details={details} canManage={canManage} />
      {source !== 'Manual' && <SensorPlacements details={details} canManage={canManage} />}
      {canManage && !removedAt && <ConnectionTest id={channel.id} />}
      {source !== 'Manual' && <ConnectionEvents channelId={channel.id} />}
      {canManage && channel.isActive && source !== 'Manual' && <SampleCheck channel={channel} />}
      {source !== 'Manual' && <ChannelSamples channel={channel} />}
    </VStack>
  );
}

/** One channel: where its values come from, and whether they count for its meter. */
export default function ChannelPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const account = useSignedIn();
  const { data, error } = useChannel(id);
  const canManage = data !== undefined && isAllowedIn(account, 'ManageWorkOrders', data.channel.meter.facilityId);
  return (
    <Page
      title={data?.channel.name ?? t('channels.channel')}
      actions={(
        <>
          {canManage && <Button label={t('departments.edit')} href={editChannelAddress(id)} />}
          <Link href={CHANNELS_ADDRESS}>{t('channels.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} details={data} canManage={canManage} />}
    </Page>
  );
}

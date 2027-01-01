import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, type AssetDetails } from '../assets/assets';
import { channelAddress } from '../channels/channels';
import { PilotFindings } from './PilotFindings';
import { PilotSignal } from './PilotSignal';
import { pilotsAddress, usePilot, type Pilot } from './pilots';
import { proposalsOfAssetAddress } from './proposals';
import { useMethodName } from './useMethodName';

/** What the run rests on. It stands before the findings, because they say nothing without it. */
function LookedAt({ pilot }: { pilot: Pilot }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const methodName = useMethodName();
  const { asset, channel, from, to, method, methodVersion, windowHours, horizonDays, isWithoutRepairs, result, createdBy, createdAt } = pilot;
  const splitAt = dateTime(result.splitAt);
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('pilots.lookedAt')}</Heading>
      {isWithoutRepairs && <Banner status="warning" container="card" title={t('pilots.withoutRepairs')} />}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('assets.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
        <MetadataListItem label={t('pilots.sensor')}><Link href={channelAddress(channel.id)}>{channel.name}</Link></MetadataListItem>
        <MetadataListItem label={t('pilots.days')}>{t('period.span', { from: day(from), to: day(to) })}</MetadataListItem>
        <MetadataListItem label={t('pilots.learning')}>{t('pilots.untilSplit', { time: splitAt })}</MetadataListItem>
        <MetadataListItem label={t('pilots.test')}>{t('pilots.fromSplit', { time: splitAt })}</MetadataListItem>
        <MetadataListItem label={t('risks.method')}>{methodName(method, methodVersion)}</MetadataListItem>
        <MetadataListItem label={t('pilots.window')}>{t('pilots.windowHours', { count: windowHours })}</MetadataListItem>
        <MetadataListItem label={t('pilots.horizon')}>{t('risks.nextDays', { count: horizonDays })}</MetadataListItem>
        <MetadataListItem label={t('pilots.startedBy')}>{createdBy ?? t('workPage.formerMember')}</MetadataListItem>
        <MetadataListItem label={t('pilots.startedAt')}>{dateTime(createdAt)}</MetadataListItem>
      </MetadataList>
    </VStack>
  );
}

function Run({ assetId, id }: { assetId: string; id: string }) {
  const { t } = useTranslation();
  const { data, error } = usePilot(assetId, id);
  return (
    <Page
      title={data ? t('pilots.runOf', { sensor: data.channel.name }) : t('pilots.run')}
      actions={<Link href={pilotsAddress(assetId)}>{t('pilots.of')}</Link>}
    >
      <Banner status="info" container="card" title={t('pilots.limits')} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <LookedAt pilot={data} />
          <PilotSignal signal={data.result.signal} />
          <PilotFindings pilot={data} />
          <VStack gap={3}>
            <Text>{t('pilots.next')}</Text>
            <Link href={proposalsOfAssetAddress(assetId)}>{t('pilots.toProposals')}</Link>
          </VStack>
        </VStack>
      )}
    </Page>
  );
}

function OneAsset({ asset, pilotId }: { asset: AssetDetails; pilotId: string }) {
  const { t } = useTranslation();
  const canRun = isAllowedIn(useSignedIn(), 'ManageWorkOrders', asset.facilityId);
  if (canRun) {
    return <Run assetId={asset.id} id={pilotId} />;
  }

  return (
    <Page title={t('pilots.run')} actions={<Link href={assetAddress(asset.id)}>{t('reliability.backToAsset')}</Link>}>
      <Banner status="info" container="card" title={t('pilots.noRight')} />
    </Page>
  );
}

/** One pilot run: first what was looked at, then what came out, with its errors as plain as its hits. */
export default function PilotPage() {
  const { id = '', pilotId = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={`${id} ${pilotId}`} asset={data} pilotId={pilotId} /> : <Waiting error={error} />;
}

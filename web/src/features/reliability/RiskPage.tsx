import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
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
import { assetAddress } from '../assets/assets';
import { newWorkOrderAddress, workOrderAddress } from '../workOrders/workOrders';
import { ConfidenceBadge } from './ConfidenceBadge';
import { Factors } from './Factors';
import { healthAddress } from './health';
import { proposalsOfAssetAddress } from './proposals';
import { downtimeAddress } from './reliability';
import { RISKS_ADDRESS, useRisk, type Risk } from './risks';
import { useMethodName } from './useMethodName';

/** The records that a failure trend counted. The channels stand in the table of the reasons already. */
function Sources({ risk: { asset, sources } }: { risk: Risk }) {
  const { t } = useTranslation();
  const works = sources.filter(({ kind }) => kind === 'WorkOrder');
  const hasDowntimes = sources.some(({ kind }) => kind === 'Downtime');
  return (works.length > 0 || hasDowntimes) && (
    <HStack gap={3} wrap="wrap">
      {hasDowntimes && <Link href={downtimeAddress(asset.id)}>{t('risks.countedDowntimes')}</Link>}
      {works.map(({ id }, index) => <Link key={id} href={workOrderAddress(id)}>{t('risks.repairNumber', { number: index + 1 })}</Link>)}
    </HStack>
  );
}

/** What a person can do about it. The page itself plans and orders nothing. */
function Action({ risk: { action, asset, facilityId } }: { risk: Risk }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canOrder = !asset.isSample && isAllowedIn(account, 'ManageWorkOrders', facilityId);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('risks.action')}</Heading>
      <Text>{t(`risks.action${action}`)}</Text>
      <Text color="secondary">{t('risks.actionHelp')}</Text>
      {canOrder && (
        <HStack gap={3} wrap="wrap">
          <Button label={t('workOrders.new')} href={newWorkOrderAddress(asset.id)} />
          <Link href={proposalsOfAssetAddress(asset.id)}>{t('intervals.ofAsset')}</Link>
        </HStack>
      )}
    </VStack>
  );
}

function Details({ risk }: { risk: Risk }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const methodName = useMethodName();
  const { asset, kind, confidence, reason, horizonDays, method, methodVersion, observedAt, checkedAt, endedAt, factors } = risk;
  return (
    <VStack gap={6}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('assets.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
        <MetadataListItem label={t('health.title')}><Link href={healthAddress(asset.id)}>{t('health.of')}</Link></MetadataListItem>
        <MetadataListItem label={t('locations.state')}>
          {endedAt ? t('risks.endedOn', { time: dateTime(endedAt) }) : <Badge variant="warning" label={t('risks.open')} />}
        </MetadataListItem>
        <MetadataListItem label={t('risks.confidence')}>
          <VStack gap={1}>
            <ConfidenceBadge confidence={confidence} />
            <Text type="supporting" color="secondary">{t(`risks.reason${reason}`)}</Text>
          </VStack>
        </MetadataListItem>
        <MetadataListItem label={t('risks.horizon')}>{t('risks.nextDays', { count: horizonDays })}</MetadataListItem>
        <MetadataListItem label={t('risks.method')}>{methodName(method, methodVersion)}</MetadataListItem>
        <MetadataListItem label={t('risks.observedAt')}>{dateTime(observedAt)}</MetadataListItem>
        <MetadataListItem label={t('risks.checkedAt')}>{dateTime(checkedAt)}</MetadataListItem>
      </MetadataList>
      <VStack gap={3}>
        <Heading level={3} accessibilityLevel={2}>{t('risks.reasons')}</Heading>
        <Text color="secondary">{t(`risks.meaning${kind}`)}</Text>
        <Factors factors={factors} label={t('risks.reasons')} />
        <Sources risk={risk} />
      </VStack>
      <Action risk={risk} />
    </VStack>
  );
}

/** One risk: what stands out, compared with what, how sure that is and what a person can do. */
export default function RiskPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useRisk(id);
  return (
    <Page
      title={data ? t('risks.titleOf', { kind: t(`risks.kind${data.kind}`), asset: sampleName(t, data.asset) }) : t('risks.risk')}
      actions={<Link href={RISKS_ADDRESS}>{t('risks.all')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} risk={data} />}
    </Page>
  );
}

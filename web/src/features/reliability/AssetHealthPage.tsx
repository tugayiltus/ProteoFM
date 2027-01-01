import { Badge, type BadgeVariant } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, type AssetDetails } from '../assets/assets';
import { ConfidenceBadge } from './ConfidenceBadge';
import { Factors } from './Factors';
import { RiskReview } from './RiskReview';
import { useAssetHealth, type AssetHealthState, type HealthBasis } from './health';
import { pilotsAddress } from './pilots';
import { riskAddress } from './risks';
import { useMethodName } from './useMethodName';

type AssetHealth = components['schemas']['AssetHealth'];

const STATES: Record<AssetHealthState, BadgeVariant> = { Good: 'success', Watch: 'warning', Poor: 'error', Unknown: 'neutral' };

/** One comparison that the assessment rests on. Without enough data it says so, and never that nothing stands out. */
function Basis({ basis: { kind, isSign, confidence, reason, horizonDays, factors } }: { basis: HealthBasis }) {
  const { t } = useTranslation();
  const title = t(`risks.kind${kind}`);
  const isKnown = confidence !== 'Insufficient';
  return (
    <VStack gap={3}>
      <Heading level={4} accessibilityLevel={3}>{title}</Heading>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('health.finding')}>
          {!isKnown && <Badge variant="neutral" label={t('health.notKnown')} />}
          {isKnown && <Badge variant={isSign ? 'warning' : 'success'} label={t(isSign ? 'health.sign' : 'health.noSign')} />}
        </MetadataListItem>
        <MetadataListItem label={t('risks.confidence')}>
          <VStack gap={1}>
            <ConfidenceBadge confidence={confidence} />
            <Text type="supporting" color="secondary">{t(`risks.reason${reason}`)}</Text>
          </VStack>
        </MetadataListItem>
        <MetadataListItem label={t('risks.horizon')}>{t('risks.nextDays', { count: horizonDays })}</MetadataListItem>
      </MetadataList>
      {factors.length > 0 && <Factors factors={factors} label={`${t('risks.reasons')}: ${title}`} />}
    </VStack>
  );
}

function Assessment({ health }: { health: AssetHealth }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const methodName = useMethodName();
  const { state, confidence, assessedAt, lastValueAt, method, methodVersion, basis, risks } = health;
  return (
    <VStack gap={6}>
      {state === 'Unknown' && <Banner status="info" container="card" title={t('health.noAssessment')} />}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('health.state')}><Badge variant={STATES[state]} label={t(`health.state${state}`)} /></MetadataListItem>
        <MetadataListItem label={t('risks.confidence')}><ConfidenceBadge confidence={confidence} /></MetadataListItem>
        <MetadataListItem label={t('health.lastValueAt')}>{lastValueAt ? dateTime(lastValueAt) : t('health.neverValue')}</MetadataListItem>
        <MetadataListItem label={t('health.assessedAt')}>{dateTime(assessedAt)}</MetadataListItem>
        <MetadataListItem label={t('risks.method')}>{methodName(method, methodVersion)}</MetadataListItem>
      </MetadataList>
      <VStack gap={4}>
        <Heading level={3} accessibilityLevel={2}>{t('health.basis')}</Heading>
        {basis.map((item) => <Basis key={item.kind} basis={item} />)}
      </VStack>
      <VStack gap={3}>
        <Heading level={3} accessibilityLevel={2}>{t('health.risks')}</Heading>
        {risks.length === 0 && <Text color="secondary">{t('health.noRisks')}</Text>}
        {risks.map(({ id, kind, action }) => (
          <HStack key={id} gap={3} wrap="wrap">
            <Link href={riskAddress(id)}>{t(`risks.kind${kind}`)}</Link>
            <Text color="secondary">{t(`risks.action${action}`)}</Text>
          </HStack>
        ))}
      </VStack>
    </VStack>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useAssetHealth(asset.id);
  return (
    <Page
      title={t('health.titleOf', { asset: sampleName(t, asset) })}
      actions={(
        <>
          {isAllowedIn(account, 'ManageWorkOrders', asset.facilityId) && <Link href={pilotsAddress(asset.id)}>{t('pilots.of')}</Link>}
          <Link href={assetAddress(asset.id)}>{t('reliability.backToAsset')}</Link>
        </>
      )}
    >
      <Text color="secondary">{t('health.help')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Assessment health={data} />}
      {isAllowedIn(account, 'ViewReports', asset.facilityId) && <RiskReview assetId={asset.id} />}
    </Page>
  );
}

/** How an asset is doing, why, and how often the method was wrong about it in the past. */
export default function AssetHealthPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}

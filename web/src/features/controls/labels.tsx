import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { assetAddress, assetEntry } from '../assets/assets';
import {
  CERTIFICATE_COLORS, LAST_CONTROL_COLORS, OUTCOME_COLORS, PLAN_COLORS,
  type CertificateState, type ControlOutcome, type ControlPlanItem, type ControlPlanState, type LastControlState,
} from './controls';

export function PlanState({ state }: { state: ControlPlanState }) {
  const { t } = useTranslation();
  return <Badge variant={PLAN_COLORS[state]} label={t(`checks.planState.${state}`)} />;
}

export function Outcome({ outcome }: { outcome: ControlOutcome | null }) {
  const { t } = useTranslation();
  return outcome ? <Badge variant={OUTCOME_COLORS[outcome]} label={t(`checks.outcome.${outcome}`)} /> : <Text>–</Text>;
}

export function CertificateBadge({ state }: { state: CertificateState }) {
  const { t } = useTranslation();
  return <Badge variant={CERTIFICATE_COLORS[state]} label={t(`checks.certificateState.${state}`)} />;
}

export function LastControlBadge({ state }: { state: LastControlState }) {
  const { t } = useTranslation();
  return <Badge variant={LAST_CONTROL_COLORS[state]} label={t(`checks.lastControlState.${state}`)} />;
}

export function ToleranceBadge({ isWithin }: { isWithin: boolean }) {
  const { t } = useTranslation();
  return <Badge variant={isWithin ? 'success' : 'error'} label={t(isWithin ? 'checks.within' : 'checks.outside')} />;
}

export function AssetLink({ asset }: { asset: ControlPlanItem['asset'] }) {
  const { t } = useTranslation();
  return <Link href={assetAddress(asset.id)}>{assetEntry(t, asset).label}</Link>;
}

/** The person or the outside body that inspects. */
export function Inspector({ of: { inspector, outsideBody } }: { of: Pick<ControlPlanItem, 'inspector' | 'outsideBody'> }) {
  const { t } = useTranslation();
  return (
    <VStack gap={0}>
      <Text>{inspector?.name ?? outsideBody ?? t('workPage.formerMember')}</Text>
      {outsideBody && <Text type="supporting" color="secondary">{t('checks.outsideBody')}</Text>}
      {inspector?.isActive === false && <Text type="supporting" color="secondary">{t('people.closed')}</Text>}
    </VStack>
  );
}

/** Stands with every record: the application promises nothing about the law. */
export function Notice() {
  const { t } = useTranslation();
  return <Text type="supporting" color="secondary">{t('complianceNotice.no_guarantee')}</Text>;
}

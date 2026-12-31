import { Badge } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';
import type { RiskConfidence } from './risks';

/** How much a statement rests on, always in words. It is never written as a number, because it is no probability. */
export function ConfidenceBadge({ confidence }: { confidence: RiskConfidence }) {
  const { t } = useTranslation();
  return <Badge variant={confidence === 'Insufficient' ? 'neutral' : 'info'} label={t(`risks.confidence${confidence}`)} />;
}

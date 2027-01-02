import { Badge, type BadgeVariant } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';
import type { AssetHealthState } from './health';

const STATES: Record<AssetHealthState, BadgeVariant> = { Good: 'success', Watch: 'warning', Poor: 'error', Unknown: 'neutral' };

/** The health of an asset as a colour and a word. */
export function HealthBadge({ state }: { state: AssetHealthState }) {
  const { t } = useTranslation();
  return <Badge variant={STATES[state]} label={t(`health.state${state}`)} />;
}

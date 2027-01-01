import { Badge, type BadgeVariant } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';
import type { ProposalState } from './proposals';

const COLORS: Record<ProposalState, BadgeVariant> = { Open: 'warning', Accepted: 'success', Rejected: 'neutral' };

export function ProposalBadge({ state }: { state: ProposalState }) {
  const { t } = useTranslation();
  return <Badge variant={COLORS[state]} label={t(`intervals.state${state}`)} />;
}

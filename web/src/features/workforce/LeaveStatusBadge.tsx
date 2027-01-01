import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { useTranslation } from 'react-i18next';
import type { LeaveStatus } from './workforce';

const VARIANTS = { Waiting: 'warning', Approved: 'success', Rejected: 'error', Cancelled: 'neutral' } as const satisfies Record<LeaveStatus, BadgeProps['variant']>;

export function LeaveStatusBadge({ status }: { status: LeaveStatus }) {
  const { t } = useTranslation();
  return <Badge variant={VARIANTS[status]} label={t(`workforce.leaveStatus.${status}`)} />;
}

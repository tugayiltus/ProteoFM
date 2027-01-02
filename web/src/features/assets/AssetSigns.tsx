import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { StatusDot, type StatusDotProps } from '@astryxdesign/core/StatusDot';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Criticality, OperatingStatus } from './assets';

const STATUS_COLORS: Record<OperatingStatus, StatusDotProps['variant']> = {
  NotTracked: 'neutral', Running: 'success', Down: 'error', Faulty: 'error', InMaintenance: 'warning',
};

const CRITICALITY_COLORS: Record<Criticality, NonNullable<BadgeProps['variant']>> = {
  Low: 'neutral', Medium: 'info', High: 'warning', Critical: 'error',
};

/** What an asset does now. The word says it, and the colour only helps to find it in a long list. */
export function StatusSign({ status }: { status: OperatingStatus }) {
  const { t } = useTranslation();
  const name = t(`assets.${status}`);
  return <Text><StatusDot variant={STATUS_COLORS[status]} label={name} aria-hidden /> {name}</Text>;
}

/** How much depends on an asset. */
export function CriticalitySign({ criticality }: { criticality: Criticality }) {
  const { t } = useTranslation();
  return <Badge variant={CRITICALITY_COLORS[criticality]} label={t(`assets.${criticality}`)} />;
}

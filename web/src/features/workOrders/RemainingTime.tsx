import { Badge } from '@astryxdesign/core/Badge';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAmounts } from '../reports/useAmounts';

/** How long work still has, or how long it is late. The words say it, the colour only repeats it. */
export function RemainingTime({ minutes }: { minutes: number | null }) {
  const { t } = useTranslation();
  const { lasting } = useAmounts();
  if (minutes === null) {
    return null;
  }

  return minutes < 0
    ? <Badge variant="error" label={t('workOrders.late', { time: lasting(-minutes) })} />
    : <Text type="supporting" color="secondary">{t('workOrders.left', { time: lasting(minutes) })}</Text>;
}

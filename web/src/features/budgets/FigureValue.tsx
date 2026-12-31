import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useMoney } from '../purchasing/useMoney';
import type { Hidden } from './figures';

interface Props { value: number | null; currency: string; hidden: Hidden; hasOver?: boolean; isStrong?: boolean }

/** One amount of a plan. What the person may not see is said with its reason, because nothing shown is not the same as zero. */
export function FigureValue({ value, currency, hidden: { labour, orders }, hasOver = false, isStrong = false }: Props) {
  const { t } = useTranslation();
  const { money } = useMoney();
  return (
    <VStack gap={0.5}>
      <Text {...(isStrong && { weight: 'semibold' as const })}>{value === null ? t('annualBudgets.notShown') : money(value, currency)}</Text>
      {value !== null && (labour || orders) && <Text type="supporting" color="secondary">{t('costs.partOnly')}</Text>}
      {labour && <Text type="supporting" color="secondary">{t('annualBudgets.withoutLabour')}</Text>}
      {orders && <Text type="supporting" color="secondary">{t('annualBudgets.withoutOrders')}</Text>}
      {hasOver && value !== null && value < 0 && <Text type="supporting">{t('budgets.over')}</Text>}
    </VStack>
  );
}

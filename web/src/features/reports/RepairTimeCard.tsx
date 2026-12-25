import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { FigureCard } from './FigureCard';
import { useAmounts } from './useAmounts';

/** The average of nothing is not zero, so it is said in words. */
export function RepairTimeCard({ time: { averageHours, count } }: { time: components['schemas']['RepairTime'] }) {
  const { t } = useTranslation();
  const { hours } = useAmounts();
  return averageHours === null
    ? <FigureCard name={t('dashboard.repairTime')} value="–" note={t('dashboard.noRepair')} />
    : <FigureCard name={t('dashboard.repairTime')} value={hours(averageHours)} note={t('dashboard.repairFrom', { count })} />;
}

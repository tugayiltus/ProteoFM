import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { DayInput } from '../assets/DayInput';
import { periodAddress, withDay } from '../reports/period';
import { daysOf } from './days';

/** The days that figures are about. The choice stands in the address, and without one the server takes its usual period. */
export function DaysFilter({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const days = daysOf(address);
  const day = (name: 'from' | 'to') => ({
    value: days[name] ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay(days, name, next || null))),
    isRequired: false,
  });
  return (
    <>
      <DayInput label={t('period.from')} input={day('from')} />
      <DayInput label={t('period.to')} input={day('to')} />
    </>
  );
}

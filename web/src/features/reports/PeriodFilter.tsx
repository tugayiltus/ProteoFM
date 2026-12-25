import { ToggleButton } from '@astryxdesign/core/ToggleButton';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { DayInput } from '../assets/DayInput';
import { isEmpty, periodAddress, withDay, type Period } from './period';

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  period: Period;
  /** Whether the page is about today when nobody has chosen a period. */
  isTodayDefault?: boolean;
}

/** Today, or the days between two dates. The choice stands in the address. */
export function PeriodFilter({ address, period, isTodayDefault = false }: Props) {
  const { t } = useTranslation();
  const isToday = period.today || (isTodayDefault && isEmpty(period));
  const day = (name: 'from' | 'to') => ({
    value: period[name] ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay(period, name, next || null))),
    isRequired: false,
  });
  return (
    <>
      <ToggleButton
        label={t('period.today')}
        isPressed={isToday}
        onPressedChange={(isPressed) => address.changeAll(periodAddress({ today: isPressed && !isTodayDefault, from: null, to: null }))}
      />
      <DayInput label={t('period.from')} input={day('from')} />
      <DayInput label={t('period.to')} input={day('to')} />
    </>
  );
}

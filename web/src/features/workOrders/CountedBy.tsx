import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { periodAddress, type Period } from '../reports/period';
import { usePeriodText } from '../reports/usePeriodText';
import { typeName, useAllWorkTypes } from '../workCatalog/workCatalog';
import type { WorkMeasure } from './workOrders';

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  measure: WorkMeasure | null;
  type: string | null;
  period: Period;
}

/** The filters that a figure of the dashboard or of the report brings along. Each one can be taken away. */
export function CountedBy({ address, measure, type, period }: Props) {
  const { t } = useTranslation();
  const days = usePeriodText()(period);
  const { data: types } = useAllWorkTypes(type !== null);
  const known = types?.find(({ id }) => id === type);
  if (!measure && !type && !days) {
    return null;
  }

  return (
    <HStack gap={2} wrap="wrap" vAlign="center" role="group" aria-label={t('workOrders.countedBy')}>
      <Text type="supporting" color="secondary">{t('workOrders.countedBy')}</Text>
      {measure && <Token label={t(`workMeasure.${measure}`)} onRemove={() => address.change('measure', null)} />}
      {type && <Token label={known ? typeName(t, known) : t('approvals.workType')} onRemove={() => address.change('type', null)} />}
      {days && <Token label={days} onRemove={() => address.changeAll(periodAddress({ today: false, from: null, to: null }))} />}
    </HStack>
  );
}

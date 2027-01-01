import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useMoney } from '../purchasing/useMoney';
import { useAmounts } from '../reports/useAmounts';
import type { Proposal } from './proposals';
import { useIntervalText } from './useIntervalText';

const CELL_WIDTH = 110;

/** The present plan beside the proposed one. What a person may not see is named, so nobody takes it for nothing. */
export function Comparison({ proposal: { present, proposed, costs, isWithoutLabour } }: { proposal: Proposal }) {
  const { t } = useTranslation();
  const { hoursOf } = useAmounts();
  const { money } = useMoney();
  const intervalText = useIntervalText();
  const rows = [
    { id: 'interval', what: t('intervals.change'), present: intervalText(present), proposed: intervalText(proposed) },
    { id: 'work', what: t('intervals.work'), present: hoursOf(present.workMinutes), proposed: hoursOf(proposed.workMinutes) },
    { id: 'downtime', what: t('intervals.downtime'), present: hoursOf(present.downtimeMinutes), proposed: hoursOf(proposed.downtimeMinutes) },
    ...(costs ?? []).map((cost) => ({
      id: cost.currency, what: t('intervals.cost'), present: money(cost.present, cost.currency), proposed: money(cost.proposed, cost.currency),
    })),
  ];
  const column = { width: proportional(1, { minWidth: CELL_WIDTH }) };
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('intervals.compare')}</Heading>
      <Text color="secondary">{t('intervals.compareHelp')}</Text>
      <Table<(typeof rows)[number] & Record<string, unknown>>
        aria-label={t('intervals.compare')}
        data={rows}
        idKey="id"
        columns={[
          { key: 'what', header: t('intervals.what'), ...column },
          { key: 'present', header: t('intervals.present'), align: 'end', ...column },
          { key: 'proposed', header: t('intervals.proposed'), align: 'end', ...column },
        ]}
      />
      {costs === null && <Text>{t('intervals.costHidden')}</Text>}
      {costs?.length === 0 && <Text>{t('intervals.noCost')}</Text>}
      {costs !== null && isWithoutLabour && <Text>{t('intervals.withoutLabour')}</Text>}
    </VStack>
  );
}

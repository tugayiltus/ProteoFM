import { Banner } from '@astryxdesign/core/Banner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useMoney } from '../purchasing/useMoney';
import { useCostSummary, type CostFilter, type CostTotal } from './costs';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const AMOUNT_WIDTH = 140;
const width = proportional(1, { minWidth: AMOUNT_WIDTH });

/** The sums of the server. Amounts of two currencies are never added up, and a sum without all labour says so in its own name. */
export function CostTotals({ filter }: { filter: CostFilter }) {
  const { t, i18n } = useTranslation();
  const { money } = useMoney();
  const { data, error } = useCostSummary(filter);
  if (!data) {
    return <ProblemBanner error={error} />;
  }

  const { totals, uncountedMinutes, unpricedMovements, isWithoutLabour } = data;
  return (
    <VStack gap={3}>
      <ProblemBanner error={error} />
      {isWithoutLabour && <Banner status="info" title={t('costs.noLabour')} description={t('costs.noLabourHelp')} />}
      {uncountedMinutes > 0 && <Text>{t('costs.uncounted', { count: uncountedMinutes, minutes: new Intl.NumberFormat(i18n.language).format(uncountedMinutes) })}</Text>}
      {unpricedMovements > 0 && <Text>{t('costs.unpriced', { count: unpricedMovements })}</Text>}
      {totals.length > 0 && (
        <FigureTable<CostTotal & Record<string, unknown>>
          aria-label={t('costs.totals')}
          data={totals}
          idKey="currency"
          columns={[
            { key: 'currency', header: t('parts.currency'), width, renderCell: ({ currency }) => <Text>{currency}</Text> },
            {
              key: 'labour',
              header: t('costs.kinds.Labour'),
              width,
              renderCell: ({ labour, currency }) => (
                <VStack gap={1}>
                  {labour !== null && <Text>{money(labour, currency)}</Text>}
                  {(labour === null || isWithoutLabour) && <Text color="secondary">{t(labour === null ? 'costs.leftOut' : 'costs.partOnly')}</Text>}
                </VStack>
              ),
            },
            { key: 'parts', header: t('costs.kinds.Part'), width, renderCell: ({ parts, currency }) => <Text>{money(parts, currency)}</Text> },
            {
              key: 'outsideService',
              header: t('costs.kinds.OutsideService'),
              width,
              renderCell: ({ outsideService, currency }) => <Text>{money(outsideService, currency)}</Text>,
            },
            { key: 'other', header: t('costs.kinds.Other'), width, renderCell: ({ other, currency }) => <Text>{money(other, currency)}</Text> },
            {
              key: 'total',
              header: t(isWithoutLabour ? 'costs.partTotal' : 'costs.total'),
              width,
              renderCell: ({ total, currency }) => <Text weight="semibold">{money(total, currency)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

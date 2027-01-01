import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useMoney } from '../purchasing/useMoney';
import { DRAWN, PARTS, type Slice } from './figures';

/** The drawing has its own units and grows with the page. */
const WIDTH = 600;
const BAR_HEIGHT = 8;
const GAP = 2;
const LINE = 2;
const SWATCH = 12;
const HEIGHT = 2 * BAR_HEIGHT + GAP;
/** Each number keeps its color, whatever is shown beside it. */
const COLORS = {
  planned: 'var(--color-data-categorical-blue)',
  actual: 'var(--color-data-categorical-orange)',
  openCommitment: 'var(--color-data-categorical-purple)',
} as const;

/** The plan from zero, and below it what is spent with the open orders after it. Without a value there is no bar: one of no length would say zero. */
function barsOf({ figure }: Slice) {
  const { planned } = figure;
  const plan = planned === null ? [] : [{ series: 'planned' as const, from: 0, to: planned, value: planned }];
  let end = 0;
  const used = PARTS.flatMap((series) => {
    const value = figure[series];
    const from = end;
    end += value ?? 0;
    return value === null ? [] : [{ series, from, to: end, value }];
  });
  return [...plan, ...used];
}

/** The numbers of each month, kind or site as two bars: the plan, and what is spent and ordered of it. The table below holds the same numbers, so nobody depends on a color. */
export function FigureChart({ name, slices, currency }: { name: string; slices: readonly Slice[]; currency: string }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const bars = slices.map(barsOf);
  const ends = bars.flat().flatMap(({ from, to }) => [from, to]);
  const low = Math.min(0, ...ends);
  const high = Math.max(0, ...ends);
  if (high === low) {
    return null;
  }

  const place = (value: number) => ((value - low) / (high - low)) * WIDTH;
  return (
    <VStack gap={4} role="img" aria-label={t('reportResult.chart', { name, count: slices.length })}>
      <HStack gap={3} wrap="wrap">
        {DRAWN.map((series) => (
          <HStack key={series} gap={1} vAlign="center">
            <svg viewBox={`0 0 ${SWATCH} ${SWATCH}`} width={SWATCH} height={SWATCH}><rect width={SWATCH} height={SWATCH} rx={GAP} fill={COLORS[series]} /></svg>
            <Text type="supporting">{t(`annualBudgets.series.${series}`)}</Text>
          </HStack>
        ))}
      </HStack>
      {slices.map(({ key, label }, row) => (
        <VStack key={key} gap={0.5}>
          <Text type="supporting">{label}</Text>
          <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%">
            <path d={`M${place(0)} 0V${HEIGHT}`} stroke="var(--color-border)" strokeWidth={LINE} />
            {bars[row]?.map(({ series, from, to, value }) => (
              <rect
                key={series} x={place(Math.min(from, to))} y={series === 'planned' ? 0 : BAR_HEIGHT + GAP} width={place(Math.max(from, to)) - place(Math.min(from, to))}
                height={BAR_HEIGHT} fill={COLORS[series]}
              >
                <title>{`${label}, ${t(`annualBudgets.series.${series}`)}: ${money(value, currency)}`}</title>
              </rect>
            ))}
          </svg>
        </VStack>
      ))}
    </VStack>
  );
}

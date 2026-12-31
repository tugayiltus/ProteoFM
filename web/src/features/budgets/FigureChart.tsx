import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useMoney } from '../purchasing/useMoney';
import { SERIES, type Slice } from './figures';

/** The drawing has its own units and grows with the page. */
const WIDTH = 600;
const BAR_HEIGHT = 8;
const GAP = 2;
const LINE = 2;
const CORNER = 4;
const SWATCH = 12;
const HEIGHT = SERIES.length * (BAR_HEIGHT + GAP) - GAP;
/** Each number keeps its color, whatever is shown beside it. */
const COLORS = {
  planned: 'var(--color-data-categorical-blue)',
  actual: 'var(--color-data-categorical-orange)',
  openCommitment: 'var(--color-data-categorical-purple)',
  available: 'var(--color-data-categorical-green)',
  forecast: 'var(--color-data-categorical-pink)',
} as const;

/** The numbers of each month, kind or site as bars from zero. The table below holds the same numbers, so nobody depends on a color. */
export function FigureChart({ name, slices, currency }: { name: string; slices: readonly Slice[]; currency: string }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const values = slices.flatMap(({ figure }) => SERIES.map((series) => figure[series] ?? 0));
  const low = Math.min(0, ...values);
  const high = Math.max(0, ...values);
  if (high === low) {
    return null;
  }

  const place = (value: number) => ((value - low) / (high - low)) * WIDTH;
  return (
    <VStack gap={4} role="img" aria-label={t('reportResult.chart', { name, count: slices.length })}>
      <HStack gap={3} wrap="wrap">
        {SERIES.map((series) => (
          <HStack key={series} gap={1} vAlign="center">
            <svg viewBox={`0 0 ${SWATCH} ${SWATCH}`} width={SWATCH} height={SWATCH}><rect width={SWATCH} height={SWATCH} rx={GAP} fill={COLORS[series]} /></svg>
            <Text type="supporting">{t(`annualBudgets.series.${series}`)}</Text>
          </HStack>
        ))}
      </HStack>
      {slices.map(({ key, label, figure }) => (
        <VStack key={key} gap={0.5}>
          <Text type="supporting">{label}</Text>
          <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%">
            <path d={`M${place(0)} 0V${HEIGHT}`} stroke="var(--color-border)" strokeWidth={LINE} />
            {SERIES.map((series, index) => {
              const value = figure[series];
              // Without a value there is no bar. A bar of no length would say zero.
              return value !== null && (
                <rect
                  key={series} x={Math.min(place(0), place(value))} y={index * (BAR_HEIGHT + GAP)} width={Math.abs(place(value) - place(0))}
                  height={BAR_HEIGHT} rx={CORNER} fill={COLORS[series]}
                >
                  <title>{`${label}, ${t(`annualBudgets.series.${series}`)}: ${money(value, currency)}`}</title>
                </rect>
              );
            })}
          </svg>
        </VStack>
      ))}
    </VStack>
  );
}

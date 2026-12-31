import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { ChartPoint } from '../reportCatalogue/SliceChart';
import { useFigures } from '../reportCatalogue/useFigures';

/** The drawing has its own units. */
const SIZE = 120;
const CENTER = SIZE / 2;
const RADIUS = 48;
const THICKNESS = 14;
const GAP = 2;
const LENGTH = 2 * Math.PI * RADIUS;
const SWATCH = 12;
const HUNDRED = 100;
/** The fixed order of the colors. What does not fit becomes one part of its own, because more colors cannot be told apart. */
const COLORS = ['blue', 'orange', 'purple', 'green', 'pink'].map((name) => `var(--color-data-categorical-${name})`);
const REST_COLOR = 'var(--color-text-secondary)';
const REST = 'rest';

/** The largest parts, and the others together. A part of nothing or less has no length on a ring. */
function partsOf(points: readonly ChartPoint[], other: string) {
  const all = points.flatMap(({ key, label, value }) => (value !== null && value > 0 ? [{ key, label, value }] : [])).sort((a, b) => b.value - a.value);
  const shown = all.length > COLORS.length ? all.slice(0, COLORS.length - 1) : all;
  const rest = all.slice(shown.length).reduce((sum, { value }) => sum + value, 0);
  const parts = shown.map((part, position) => ({ ...part, color: COLORS[position] ?? REST_COLOR }));
  return rest > 0 ? [...parts, { key: REST, label: other, value: rest, color: REST_COLOR }] : parts;
}

/** The parts of a whole. Each part has its name, its value and its share beside the ring, so nobody depends on a color. */
export function RingChart({ name, points, write }: { name: string; points: readonly ChartPoint[]; write: (value: number) => string }) {
  const { t } = useTranslation();
  const { amount } = useFigures();
  const parts = partsOf(points, t('dashboards.otherParts'));
  const total = parts.reduce((sum, { value }) => sum + value, 0);
  if (total === 0) {
    return null;
  }

  const placed = parts.map((part, position) => ({
    ...part,
    start: (parts.slice(0, position).reduce((sum, { value }) => sum + value, 0) / total) * LENGTH,
    length: (part.value / total) * LENGTH,
    share: amount((part.value / total) * HUNDRED, 'Percent'),
  }));
  return (
    <HStack gap={3} wrap="wrap" vAlign="center" role="img" aria-label={t('reportResult.chart', { name, count: points.length })}>
      <svg viewBox={`0 0 ${SIZE} ${SIZE}`} width={SIZE} height={SIZE}>
        {placed.map(({ key, label, value, color, start, length, share }) => (
          <circle
            key={key} cx={CENTER} cy={CENTER} r={RADIUS} fill="none" stroke={color} strokeWidth={THICKNESS}
            strokeDasharray={`${placed.length > 1 ? Math.max(GAP, length - GAP) : length} ${LENGTH}`} strokeDashoffset={-start}
            transform={`rotate(-90 ${CENTER} ${CENTER})`}
          >
            <title>{`${label}: ${write(value)}, ${share}`}</title>
          </circle>
        ))}
      </svg>
      <VStack gap={1}>
        {placed.map(({ key, label, value, color, share }) => (
          <HStack key={key} gap={1} vAlign="center">
            <svg viewBox={`0 0 ${SWATCH} ${SWATCH}`} width={SWATCH} height={SWATCH}><rect width={SWATCH} height={SWATCH} rx={GAP} fill={color} /></svg>
            <Text type="supporting">{`${label}: ${write(value)}, ${share}`}</Text>
          </HStack>
        ))}
      </VStack>
    </HStack>
  );
}

import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { MeterLine } from './meters';
import { useAmounts } from './useAmounts';

/** The drawing has its own units and grows with the page. */
const WIDTH = 600;
const HEIGHT = 200;
const EDGE = 8;
const POINT = 4;

const scale = (value: number, from: number, to: number, size: number) => (
  EDGE + (from === to ? 0.5 : (value - from) / (to - from)) * (size - 2 * EDGE)
);

/** The course of the readings. The table below holds the same values, so nobody depends on the drawing. */
export function MeterChart({ name, unit, lines }: { name: string; unit: string; lines: readonly MeterLine[] }) {
  const { t } = useTranslation();
  const { date } = useDates();
  const amount = useAmounts();
  const points = lines.filter(({ correctedById }) => correctedById === null)
    .map(({ id, epoch, value, observedAt }) => ({ id, epoch, value, observedAt, time: Date.parse(observedAt) }))
    .sort((one, other) => one.epoch - other.epoch || one.time - other.time || one.value - other.value);
  const [first, last] = [points[0], points.at(-1)];
  if (!first || !last || points.length < 2) {
    return null;
  }

  const [times, values] = [points.map(({ time }) => time), points.map(({ value }) => value)];
  const [start, end, low, high] = [Math.min(...times), Math.max(...times), Math.min(...values), Math.max(...values)];
  const placed = points.map((point) => ({
    ...point, x: scale(point.time, start, end, WIDTH), y: HEIGHT - scale(point.value, low, high, HEIGHT),
  }));
  // A new counter begins a line of its own, because the fall between two counters is no use.
  const epochs = [...new Set(placed.map(({ epoch }) => epoch))];
  const text = {
    name, count: points.length, low: amount(low, unit), high: amount(high, unit),
    from: date(first.observedAt), to: date(last.observedAt), last: amount(last.value, unit),
  };
  return (
    <VStack gap={1}>
      <Text type="supporting" color="secondary">{amount(high, unit)}</Text>
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%" role="img" aria-label={t('meters.chartText', text)}>
        <path d={`M0 ${HEIGHT - 1}H${WIDTH}`} stroke="var(--color-border)" />
        {epochs.map((epoch) => (
          <polyline
            key={epoch}
            points={placed.filter((point) => point.epoch === epoch).map(({ x, y }) => `${x},${y}`).join(' ')}
            fill="none"
            stroke="var(--color-accent)"
            strokeWidth={2}
          />
        ))}
        {placed.map(({ id, x, y }) => <circle key={id} cx={x} cy={y} r={POINT} fill="var(--color-accent)" />)}
      </svg>
      <Text type="supporting" color="secondary">{amount(low, unit)}</Text>
      <HStack gap={2} justify="between" wrap="wrap">
        <Text type="supporting" color="secondary">{text.from}</Text>
        <Text type="supporting" color="secondary">{text.to}</Text>
      </HStack>
    </VStack>
  );
}

import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useAmounts } from './useAmounts';

/** The drawing has its own units and grows with the page. */
const WIDTH = 600;
const HEIGHT = 200;
const EDGE = 8;
const POINT = 4;

export interface ChartPoint {
  id: string;
  value: number;
  observedAt: string;
  /** Points with the same number are joined by a line. */
  line: number;
  /** Drawn as a cross, so that nobody has to tell two colors apart. */
  isOutside?: boolean;
}

/** A limit during the time in which it counted. */
export interface ChartLimit { id: string; value: number; from: string; to: string }

const NO_LIMITS: readonly ChartLimit[] = [];

interface Props {
  name: string;
  unit: string;
  /** In the order in which they are joined. */
  points: readonly ChartPoint[];
  limits?: readonly ChartLimit[];
  /** The end of the drawing, when it goes on after the last point. */
  until?: string;
}

const scale = (value: number, from: number, to: number, size: number) => (
  EDGE + (from === to ? 0.5 : (value - from) / (to - from)) * (size - 2 * EDGE)
);

const cross = (x: number, y: number) => (
  `M${x - POINT} ${y - POINT}L${x + POINT} ${y + POINT}M${x - POINT} ${y + POINT}L${x + POINT} ${y - POINT}`
);

/** The course of readings. A table beside it holds the same values, so nobody depends on the drawing. */
export function ReadingChart({ name, unit, points, limits = NO_LIMITS, until }: Props) {
  const { t } = useTranslation();
  const { date } = useDates();
  const amount = useAmounts();
  const [first, last] = [points[0], points.at(-1)];
  if (!first || !last || points.length < 2) {
    return null;
  }

  const times = points.map(({ observedAt }) => Date.parse(observedAt));
  const values = points.map(({ value }) => value);
  const [low, high] = [Math.min(...values), Math.max(...values)];
  const borders = [...values, ...limits.map(({ value }) => value)];
  const [bottom, top] = [Math.min(...borders), Math.max(...borders)];
  const start = Math.min(...times);
  const end = Math.max(...times, ...(until ? [Date.parse(until)] : []));
  const across = (instant: string) => scale(Math.min(Math.max(Date.parse(instant), start), end), start, end, WIDTH);
  const up = (value: number) => HEIGHT - scale(value, bottom, top, HEIGHT);
  const placed = points.map((point) => ({ ...point, x: across(point.observedAt), y: up(point.value) }));
  const lines = [...new Set(placed.map(({ line }) => line))];
  const text = {
    name, count: points.length, low: amount(low, unit), high: amount(high, unit),
    from: date(first.observedAt), to: date(last.observedAt), last: amount(last.value, unit),
  };
  return (
    <VStack gap={1}>
      <Text type="supporting" color="secondary">{amount(top, unit)}</Text>
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%" role="img" aria-label={t('meters.chartText', text)}>
        <path d={`M0 ${HEIGHT - 1}H${WIDTH}`} stroke="var(--color-border)" />
        {limits.map(({ id, value, from, to }) => (
          <path key={id} d={`M${across(from)} ${up(value)}H${across(to)}`} stroke="var(--color-text-secondary)" strokeDasharray="6 4" />
        ))}
        {lines.map((line) => (
          <polyline
            key={line}
            points={placed.filter((point) => point.line === line).map(({ x, y }) => `${x},${y}`).join(' ')}
            fill="none"
            stroke="var(--color-accent)"
            strokeWidth={2}
          />
        ))}
        {placed.map(({ id, x, y, isOutside }) => (isOutside
          ? <path key={id} d={cross(x, y)} stroke="var(--color-text-error)" strokeWidth={3} />
          : <circle key={id} cx={x} cy={y} r={POINT} fill="var(--color-accent)" />))}
      </svg>
      <Text type="supporting" color="secondary">{amount(bottom, unit)}</Text>
      <HStack gap={2} justify="between" wrap="wrap">
        <Text type="supporting" color="secondary">{text.from}</Text>
        <Text type="supporting" color="secondary">{until ? date(until) : text.to}</Text>
      </HStack>
    </VStack>
  );
}

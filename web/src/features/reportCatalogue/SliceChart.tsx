import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';

/** The drawing has its own units and grows with the page. */
const WIDTH = 600;
const HEIGHT = 200;
const EDGE = 8;
const POINT = 4;
const LINE = 2;
/** The space between two columns, and the widest that a column gets. */
const GAP = 2;
const WIDEST_COLUMN = 40;
const CORNER = 4;
const BAR_HEIGHT = 10;

export interface ChartPoint {
  key: string;
  label: string;
  value: number | null;
  /** What stands beside the drawing instead of the bare value, such as the reason why there is none. */
  text?: string;
}
/** Points in time stand beside each other, other slices below each other, so that their names have room. */
export type ChartShape = 'Column' | 'Line' | 'Bar';

interface Props {
  /** What is drawn, for a screen reader. */
  name: string;
  shape: ChartShape;
  points: readonly ChartPoint[];
  write: (value: number | null) => string;
  /** A color of the theme. The text beside the drawing never depends on it. */
  color?: string;
}

const textOf = ({ value, text }: ChartPoint, write: Props['write']) => text ?? write(value);
const titled = (point: ChartPoint, write: Props['write']) => `${point.label}: ${textOf(point, write)}`;

/** The lowest and the highest value of the drawing. A length only says something when it starts at zero. */
const range = (points: readonly ChartPoint[]): [number, number] => {
  const values = points.map(({ value }) => value ?? 0);
  return [Math.min(0, ...values), Math.max(0, ...values)];
};

const scale = (value: number, [low, high]: [number, number], size: number) => (high === low ? 0 : ((value - low) / (high - low)) * size);

function Bars({ points, write, color }: Required<Pick<Props, 'points' | 'write' | 'color'>>) {
  const ends = range(points);
  const zero = scale(0, ends, WIDTH);
  return points.map((point) => {
    const end = scale(point.value ?? 0, ends, WIDTH);
    return (
      <VStack key={point.key} gap={0.5}>
        <HStack gap={2} justify="between" wrap="wrap">
          <Text type="supporting">{point.label}</Text>
          <Text type="supporting">{textOf(point, write)}</Text>
        </HStack>
        <svg viewBox={`0 0 ${WIDTH} ${BAR_HEIGHT}`} width="100%">
          <title>{titled(point, write)}</title>
          <path d={`M${zero} 0V${BAR_HEIGHT}`} stroke="var(--color-border)" strokeWidth={LINE} />
          <rect x={Math.min(zero, end)} width={Math.abs(end - zero)} height={BAR_HEIGHT} rx={CORNER} fill={color} />
        </svg>
      </VStack>
    );
  });
}

/** Without a value the line stops, so that nobody reads one into the gap. */
function pieces(points: readonly { x: number; y: number | null }[]) {
  const all: string[][] = [[]];
  for (const { x, y } of points) {
    if (y === null) {
      all.push([]);
    } else {
      all.at(-1)?.push(`${x},${y}`);
    }
  }

  return all.filter((piece) => piece.length > 1).map((piece) => piece.join(' '));
}

function Course({ shape, points, write, color }: Required<Omit<Props, 'name'>>) {
  const ends = range(points);
  const up = (value: number) => HEIGHT - EDGE - scale(value, ends, HEIGHT - 2 * EDGE);
  const step = (WIDTH - 2 * EDGE) / points.length;
  const column = Math.max(1, Math.min(step - GAP, WIDEST_COLUMN));
  const placed = points.map((point, position) => ({ ...point, x: EDGE + step * (position + 0.5), y: point.value === null ? null : up(point.value) }));
  const [first, last] = [points[0], points.at(-1)];
  return (
    <VStack gap={1}>
      <Text type="supporting" color="secondary">{write(ends[1])}</Text>
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%">
        <path d={`M0 ${up(0)}H${WIDTH}`} stroke="var(--color-border)" strokeWidth={LINE} />
        {shape === 'Line' && pieces(placed).map((piece) => <polyline key={piece} points={piece} fill="none" stroke={color} strokeWidth={LINE} />)}
        {placed.map((point) => (
          <g key={point.key}>
            <title>{titled(point, write)}</title>
            {/* The whole height answers to the pointer, because a mark is small. */}
            <rect x={point.x - step / 2} width={step} height={HEIGHT} fill="transparent" />
            {point.y !== null && (shape === 'Line'
              ? <circle cx={point.x} cy={point.y} r={points.length > WIDTH / (4 * POINT) ? LINE : POINT} fill={color} />
              : (
                <rect
                  x={point.x - column / 2} y={Math.min(point.y, up(0))} width={column} height={Math.abs(up(0) - point.y)}
                  rx={Math.min(CORNER, column / 2)} fill={color}
                />
              ))}
          </g>
        ))}
      </svg>
      {ends[0] < 0 && <Text type="supporting" color="secondary">{write(ends[0])}</Text>}
      <HStack gap={2} justify="between" wrap="wrap">
        <Text type="supporting" color="secondary">{first?.label}</Text>
        {points.length > 1 && <Text type="supporting" color="secondary">{last?.label}</Text>}
      </HStack>
    </VStack>
  );
}

/** One drawing of the slices of a report. A table beside it holds the same numbers, so nobody depends on the drawing. */
export function SliceChart({ name, shape, points, write, color = 'var(--color-accent)' }: Props) {
  const { t } = useTranslation();
  if (!points.some(({ value }) => value !== null)) {
    return null;
  }

  return (
    <VStack gap={2} role="img" aria-label={t('reportResult.chart', { name, count: points.length })}>
      {shape === 'Bar' ? <Bars points={points} write={write} color={color} /> : <Course shape={shape} points={points} write={write} color={color} />}
    </VStack>
  );
}

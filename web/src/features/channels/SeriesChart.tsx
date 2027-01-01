import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../meters/useAmounts';
import type { Series, SeriesPart } from './channels';
import { usePartWords } from './usePartWords';

/** The drawing has units of its own and takes the width that it gets. */
const WIDTH = 600;
const HEIGHT = 200;
/** Room for the baseline and for half a mark. */
const EDGE = 6;
const WIDEST_BAR = 24;
const BAR_SHARE = 0.75;
const HATCH = 8;
const DOT = 3;
/** The height of a value that is the same all the time. */
const MIDDLE = 0.5;

const numbersOf = ({ use, average, lowest, highest }: SeriesPart) => [use, average, lowest, highest].filter((value) => value !== null);

/** Use as bars from zero, other values as a line from the lowest to the highest with a dot at the average. A gap is hatched. */
export function SeriesChart({ series: { meter, unit, timeZone, parts } }: { series: Series }) {
  const { t } = useTranslation();
  const pattern = useId();
  const amount = useAmounts();
  const words = usePartWords(timeZone, unit);
  const { dateTimeIn } = useDates();
  const isCounter = meter.kind === 'Counter';
  const numbers = parts.flatMap(numbersOf);
  const highest = Math.max(...numbers, ...(isCounter ? [0] : []));
  const lowest = Math.min(...numbers, ...(isCounter ? [0] : []));
  const room = HEIGHT - 2 * EDGE;
  const yOf = (value: number) => HEIGHT - EDGE - (highest === lowest ? MIDDLE : (value - lowest) / (highest - lowest)) * room;
  const slot = WIDTH / parts.length;
  const bar = Math.min(WIDEST_BAR, slot * BAR_SHARE);
  const first = parts[0];
  const last = parts.at(-1);
  return (
    <VStack gap={1}>
      {numbers.length > 0 && (
        <Text type="supporting" color="secondary">
          {isCounter ? amount(highest, unit) : t('series.between', { lowest: amount(lowest, unit), highest: amount(highest, unit) })}
        </Text>
      )}
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} width="100%" role="img" aria-label={t('series.chart', { name: meter.name })}>
        <defs>
          <pattern id={pattern} width={HATCH} height={HATCH} patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
            <path d={`M0 0V${HATCH}`} stroke="var(--color-text-secondary)" strokeWidth="2" />
          </pattern>
        </defs>
        {parts.map((part, index) => {
          const left = index * slot;
          const center = left + slot / 2;
          return (
            <g key={part.startAt}>
              {part.gapSeconds > 0 && <rect x={left} y="0" width={slot} height={HEIGHT} fill={`url(#${pattern})`} opacity="0.4" />}
              {isCounter && part.use !== null && part.use > 0 && highest > 0 && (
                <rect
                  x={center - bar / 2}
                  y={yOf(part.use)}
                  width={bar}
                  height={HEIGHT - yOf(part.use)}
                  rx="2"
                  fill={part.isEstimated ? 'var(--color-background-surface)' : 'var(--color-accent)'}
                  stroke="var(--color-accent)"
                  strokeDasharray={part.isEstimated ? '4 3' : undefined}
                />
              )}
              {!isCounter && part.lowest !== null && part.highest !== null && (
                <path d={`M${center} ${yOf(part.lowest)}V${yOf(part.highest)}`} stroke="var(--color-accent)" strokeWidth="2" strokeLinecap="round" />
              )}
              {!isCounter && part.average !== null && (
                <circle
                  cx={center}
                  cy={yOf(part.average)}
                  r={DOT}
                  fill={part.isEstimated ? 'var(--color-background-surface)' : 'var(--color-accent)'}
                  stroke="var(--color-accent)"
                />
              )}
              <rect x={left} y="0" width={slot} height={HEIGHT} fill="transparent"><title>{words.whole(part)}</title></rect>
            </g>
          );
        })}
        <path d={`M0 ${HEIGHT - 1}H${WIDTH}`} stroke="var(--color-border)" />
      </svg>
      {first && last && (
        <HStack justify="between" wrap="wrap" gap={2}>
          <Text type="supporting" color="secondary">{dateTimeIn(timeZone, first.startAt)}</Text>
          <Text type="supporting" color="secondary">{dateTimeIn(timeZone, last.endAt)}</Text>
        </HStack>
      )}
      <Text type="supporting" color="secondary">{t(isCounter ? 'series.legendUse' : 'series.legendValues')}</Text>
    </VStack>
  );
}

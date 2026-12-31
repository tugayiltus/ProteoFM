import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { useAmounts } from '../reports/useAmounts';
import type { RiskFactor } from './risks';

const HOUR = 3_600_000;
/** The units of the drawing. It is stretched to the width of the page. */
const WIDTH = 100;
const HEIGHT = 10;
const HATCH = 4;

/** How much of a period a sensor was silent. The part without values is hatched and called unknown, because nobody knows what happened then. */
export function SignalGap({ gap: { value, from, until }, sensor }: { gap: RiskFactor; sensor: string }) {
  const { t } = useTranslation();
  const { hours } = useAmounts();
  const pattern = useId();
  const all = (Date.parse(until) - Date.parse(from)) / HOUR;
  const silent = all > 0 ? Math.min(value / all, 1) * WIDTH : WIDTH;
  const words = t('risks.gap', { sensor, hours: hours(value), all: hours(all) });
  return (
    <VStack gap={1}>
      <Text type="supporting">{words}</Text>
      <svg
        role="img"
        aria-label={words}
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        preserveAspectRatio="none"
        style={{ width: '100%', height: 'var(--spacing-4)', background: 'var(--color-background-muted)' }}
      >
        <defs>
          <pattern id={pattern} width={HATCH} height={HATCH} patternUnits="userSpaceOnUse">
            <path d={`M0 0V${HATCH}`} stroke="var(--color-text-secondary)" strokeWidth="1" />
          </pattern>
        </defs>
        <rect x="0" y="0" width={WIDTH - silent} height={HEIGHT} fill="var(--color-accent)">
          <title>{t('risks.withValues')}</title>
        </rect>
        <rect x={WIDTH - silent} y="0" width={silent} height={HEIGHT} fill={`url(#${pattern})`}>
          <title>{t('risks.withoutValues')}</title>
        </rect>
      </svg>
      <Text type="supporting" color="secondary">{t('risks.gapHelp')}</Text>
    </VStack>
  );
}

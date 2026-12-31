import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { barOf, endOf, rangeOf } from './timeline';
import type { Risk } from './risks';

/** The units of the drawing. It is stretched to the width of the page. */
const WIDTH = 100;
const HEIGHT = 10;

/** When unusual values were seen: one lane for each risk of the list. The table of the page holds the same times. */
export function RiskTimeline({ risks }: { risks: readonly Risk[] }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const rows = risks.filter(({ kind }) => kind === 'ChannelAnomaly');
  const range = rangeOf(rows);
  if (!range) {
    return <Text color="secondary">{t('risks.noTimeline')}</Text>;
  }

  return (
    <VStack gap={2}>
      {rows.map((risk) => {
        const { start, length } = barOf(risk, range);
        const isOpen = risk.endedAt === null;
        const words = t(isOpen ? 'risks.barOpen' : 'risks.bar', {
          asset: sampleName(t, risk.asset), from: dateTime(risk.observedAt), to: dateTime(endOf(risk)),
        });
        return (
          <VStack key={risk.id} gap={1}>
            <Text type="supporting">{words}</Text>
            <svg
              role="img"
              aria-label={words}
              viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
              preserveAspectRatio="none"
              style={{ width: '100%', height: 'var(--spacing-3)', background: 'var(--color-background-muted)' }}
            >
              <rect x={start} y={0} width={length} height={HEIGHT} style={{ fill: isOpen ? 'var(--color-warning)' : 'var(--color-text-secondary)' }}>
                <title>{words}</title>
              </rect>
            </svg>
          </VStack>
        );
      })}
      <HStack hAlign="between" gap={3} wrap="wrap">
        <Text type="supporting" color="secondary">{dateTime(range.from)}</Text>
        <Text type="supporting" color="secondary">{dateTime(range.to)}</Text>
      </HStack>
    </VStack>
  );
}

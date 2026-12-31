import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useAmounts } from '../meters/useAmounts';
import { useSpans } from './spans';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;

interface Use { use: number | null; useInGaps: number; gapSeconds: number; isComplete: boolean }

/** The columns of every table of uses: the use, the use inside gaps apart from it, and whether values are missing. */
export function useUseColumns<Row extends Use>(unitOf: (row: Row) => string) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const span = useSpans();
  return [
    {
      key: 'use', header: t('series.use'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: (row: Row) => <Text>{row.use === null ? t('series.noValue') : amount(row.use, unitOf(row))}</Text>,
    },
    {
      key: 'useInGaps', header: t('energy.inGaps'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: (row: Row) => <Text>{row.useInGaps > 0 ? amount(row.useInGaps, unitOf(row)) : t('energy.nothing')}</Text>,
    },
    {
      key: 'isComplete', header: t('energy.values'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: ({ isComplete, gapSeconds }: Row) => (
        <VStack gap={0}>
          <Text>{t(isComplete ? 'energy.complete' : 'energy.incomplete')}</Text>
          {gapSeconds > 0 && <Text type="supporting" color="secondary">{t('series.gap', { time: span(gapSeconds) })}</Text>}
        </VStack>
      ),
    },
  ];
}

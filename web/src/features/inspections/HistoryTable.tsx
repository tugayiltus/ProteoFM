import { ProgressBar } from '@astryxdesign/core/ProgressBar';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import type { Counted, HistoryCounts, InspectionHistory } from './history';
import { FULL_SCORE, useScore } from './useScore';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 160;
const COUNT_WIDTH = 110;
const COUNTS = ['planned', 'done', 'late', 'missed', 'nonconforming'] as const satisfies readonly (keyof HistoryCounts)[];

type Row = HistoryCounts & { id: string; name: string; weekOn: string };

/** Each group week by week. The bar of a score stands under its number, so the table says the same without the picture. */
export function HistoryTable({ history: { by, groups }, counted }: { history: InspectionHistory; counted: Counted }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { count } = useAmounts();
  const write = useScore();
  const rows: Row[] = groups.flatMap(({ id, name, weeks }) => weeks.map((week) => (
    { ...week[counted], id: `${id}/${week.weekOn}`, name: name ?? t(`inspectionHistory.without.${by}`), weekOn: week.weekOn }
  )));
  return (
    <FigureTable<Row & Record<string, unknown>>
      aria-label={t('inspectionHistory.title')}
      idKey="id"
      data={rows}
      columns={[
        {
          key: 'name', header: t(`inspectionHistory.by.${by}`), width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ name }) => <Text>{name}</Text>,
        },
        {
          key: 'weekOn', header: t('inspectionHistory.week'), width: proportional(1, { minWidth: NAME_WIDTH }),
          renderCell: ({ weekOn }) => <Text>{day(weekOn)}</Text>,
        },
        ...COUNTS.map((key) => ({
          key, header: t(`inspectionHistory.${key}`), width: proportional(1, { minWidth: COUNT_WIDTH }),
          renderCell: (row: Row) => <Text>{count(row[key])}</Text>,
        })),
        {
          key: 'score', header: t('inspectionHistory.score'), width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ score, scored, name }) => (
            score === null ? <Text>–</Text> : (
              <VStack gap={1}>
                <Text>{t('inspectionHistory.scoreOf', { score: write(score), scored: count(scored) })}</Text>
                <VStack aria-hidden="true"><ProgressBar label={name} isLabelHidden value={score} max={FULL_SCORE} /></VStack>
              </VStack>
            )
          ),
        },
      ]}
    />
  );
}

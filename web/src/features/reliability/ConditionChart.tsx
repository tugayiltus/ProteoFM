import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import { CONDITIONS, marksOf, minutesOf, type Condition, type Stretch } from './stretches';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
/** The units of the drawing. It is stretched to the width of the page. */
const WIDTH = 100;
const HEIGHT = 10;

/** Each lane has its words beside it, so no color carries the meaning alone. */
const COLORS: Record<Condition, string> = {
  Running: 'var(--color-success)',
  PlannedStop: 'var(--color-warning)',
  UnplannedStop: 'var(--color-error)',
};

interface Props {
  stretches: readonly Stretch[];
  /** The time zone of the site, in which every time is written. */
  timeZone: string;
}

/** When an asset ran and stood still: one lane for each condition, and the same as a table. */
export function ConditionChart({ stretches, timeZone }: Props) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { hoursOf } = useAmounts();
  const first = stretches[0];
  const last = stretches.at(-1);
  if (!first || !last) {
    return <Text color="secondary">{t('reliability.noChart')}</Text>;
  }

  const time = (instant: string) => dateTimeIn(timeZone, instant);
  const rows = stretches.map((stretch) => ({ ...stretch, id: stretch.from }));
  return (
    <VStack gap={4}>
      <VStack gap={2}>
        {CONDITIONS.map((condition) => {
          const marks = marksOf(stretches, condition);
          const name = t('dashboard.figure', {
            name: t(`reliability.${condition}`),
            count: hoursOf(marks.reduce((sum, { stretch }) => sum + minutesOf(stretch), 0)),
          });
          return (
            <VStack key={condition} gap={1}>
              <Text type="supporting">{name}</Text>
              <svg
                role="img"
                aria-label={name}
                viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
                preserveAspectRatio="none"
                style={{ width: '100%', height: 'var(--spacing-6)', background: 'var(--color-background-muted)' }}
              >
                {marks.map(({ start, length, stretch }) => (
                  <rect key={stretch.from} x={start} y={0} width={length} height={HEIGHT} style={{ fill: COLORS[condition] }}>
                    <title>{t('reliability.mark', { condition: t(`reliability.${condition}`), from: time(stretch.from), to: time(stretch.to) })}</title>
                  </rect>
                ))}
              </svg>
            </VStack>
          );
        })}
        <HStack hAlign="between" gap={3} wrap="wrap">
          <Text type="supporting" color="secondary">{time(first.from)}</Text>
          <Text type="supporting" color="secondary">{time(last.to)}</Text>
        </HStack>
      </VStack>
      <Table<(typeof rows)[number] & Record<string, unknown>>
        aria-label={t('reliability.stretches')}
        data={rows}
        idKey="id"
        columns={[
          { key: 'condition', header: t('reliability.condition'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: (row) => t(`reliability.${row.condition}`) },
          { key: 'from', header: t('fieldWork.startedAt'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: (row) => time(row.from) },
          { key: 'to', header: t('fieldWork.endedAt'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: (row) => time(row.to) },
          { key: 'length', header: t('reliability.length'), width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: (row) => hoursOf(minutesOf(row)) },
        ]}
      />
    </VStack>
  );
}

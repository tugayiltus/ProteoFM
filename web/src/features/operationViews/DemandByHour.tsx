import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SliceChart } from '../reportCatalogue/SliceChart';
import { useFigures } from '../reportCatalogue/useFigures';
import type { OperationColumn, OperationRow, OperationView } from './operationViews';
import { useCellText } from './useCellText';

/** The narrowest drawing, in pixels. On a phone the drawings of a site stand below each other. */
const CHART_WIDTH = 260;
const CHARTS_IN_ROW = 2;
/** Works and minutes have no common scale, so each has a drawing of its own over the same hours. */
const MEASURES = ['Opened', 'CapacityMinutes'] as const satisfies readonly OperationColumn['id'][];

/** What came in at each hour of the clock of a site, beside the labour that its shifts have in the same hours. */
export function DemandByHour({ view: { columns, rows } }: { view: OperationView }) {
  const { t } = useTranslation();
  const cellText = useCellText();
  const { number, amount } = useFigures();
  const find = (id: OperationColumn['id']) => columns.findIndex((column) => column.id === id);
  const cellOf = (row: OperationRow, id: OperationColumn['id']) => row.cells[find(id)] ?? {};
  const textOf = (row: OperationRow, id: OperationColumn['id']) => {
    const column = columns[find(id)];
    return column ? cellText(column, cellOf(row, id), row.timeZone) : '';
  };
  const sites = [...new Set(rows.items.map((row) => textOf(row, 'Site')))]
    .map((site) => ({ site, hours: rows.items.filter((row) => textOf(row, 'Site') === site) }));
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('operationViews.demand')}</Heading>
      {rows.total > rows.items.length && <Text type="supporting" color="secondary">{t('operationViews.thisPage')}</Text>}
      {sites.map(({ site, hours }) => (
        <Grid key={site} columns={{ minWidth: CHART_WIDTH, max: CHARTS_IN_ROW }} gap={3}>
          {MEASURES.map((measure) => {
            const name = t('operationViews.demandOf', { figure: t(`operationViews.column.${measure}`), site });
            return (
              <VStack key={measure} gap={1}>
                <Text weight="semibold">{name}</Text>
                <SliceChart
                  name={name}
                  shape="Column"
                  points={hours.map((row) => ({
                    key: row.key, label: textOf(row, 'Hour'), value: cellOf(row, measure).value ?? null, text: textOf(row, measure),
                  }))}
                  write={(value) => (measure === 'CapacityMinutes' ? amount(value, 'Minutes') : number(value ?? 0))}
                />
                {hours.every((row) => cellOf(row, measure).gap) && hours[0] && <Text type="supporting">{textOf(hours[0], measure)}</Text>}
              </VStack>
            );
          })}
        </Grid>
      ))}
    </VStack>
  );
}

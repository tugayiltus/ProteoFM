import { Badge } from '@astryxdesign/core/Badge';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { PERIOD_COLORS } from '../maintenance/maintenance';
import { FigureCard } from '../reports/FigureCard';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import type { OperationCell, OperationColumn, OperationRow, OperationView } from './operationViews';
import { isEmptyCell, useCellText } from './useCellText';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const FIGURE_WIDTH = 200;
const FIGURES_IN_ROW = 4;

/** The figures of the whole selection, not only of the page of rows below. */
export function OperationTotals({ view: { columns, totals } }: { view: OperationView }) {
  const { t } = useTranslation();
  const cellText = useCellText();
  const figures = columns.flatMap((column, position) => {
    const cell = totals[position];
    return cell && !isEmptyCell(cell) ? [{ column, cell }] : [];
  });
  return figures.length > 0 && (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('operationViews.totals')}</Heading>
      <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_ROW }} gap={3}>
        {figures.map(({ column, cell }) => (
          <FigureCard key={column.id} name={t(`operationViews.column.${column.id}`)} value={cellText(column, cell)} />
        ))}
      </Grid>
    </VStack>
  );
}

function Cell({ column, cell, row }: { column: OperationColumn; cell: OperationCell; row: OperationRow }) {
  const text = useCellText()(column, cell, row.timeZone);
  if (column.id === 'Number' && row.workOrderId && cell.text) {
    return <Link href={workOrderAddress(row.workOrderId)}>{text}</Link>;
  }

  if (cell.status) {
    return <Badge variant={STATUS_COLORS[cell.status]} label={text} />;
  }

  if (cell.maintenanceStatus) {
    return <Badge variant={PERIOD_COLORS[cell.maintenanceStatus]} label={text} />;
  }

  return <Text>{text}</Text>;
}

/** The rows of a view. The server says which columns there are, and each kind of column is written in one way. */
export function OperationTable({ name, view: { columns, rows } }: { name: string; view: OperationView }) {
  const { t } = useTranslation();
  return (
    <VStack gap={2}>
      {columns.some(({ kind }) => kind === 'Time') && <Text type="supporting" color="secondary">{t('operationViews.siteTimes')}</Text>}
      <Table<OperationRow & Record<string, unknown>>
        aria-label={name}
        idKey="key"
        data={rows.items}
        columns={columns.map((column, position) => ({
          key: column.id,
          header: t(`operationViews.column.${column.id}`),
          width: proportional(1, { minWidth: column.id === 'Title' ? TITLE_WIDTH : CELL_WIDTH }),
          renderCell: (row: OperationRow) => <Cell column={column} cell={row.cells[position] ?? {}} row={row} />,
        }))}
      />
    </VStack>
  );
}

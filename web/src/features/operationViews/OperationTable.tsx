import { Badge } from '@astryxdesign/core/Badge';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { inspectionAddress } from '../inspections/inspections';
import { PERIOD_COLORS } from '../maintenance/maintenance';
import { FigureCard } from '../reports/FigureCard';
import { STATUS_COLORS, workOrderAddress } from '../workOrders/workOrders';
import { StepMenu, type ChooseStep } from './WorkSteps';
import type { Address } from './filter';
import { worksAddress, type OperationCell, type OperationColumn, type OperationRow, type OperationView } from './operationViews';
import { isEmptyCell, useCellText } from './useCellText';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTIONS_WIDTH = 100;
const FIGURE_WIDTH = 200;
const FIGURES_IN_ROW = 4;

/** The address of the works behind a count, with the filter of the view and the page to come back to. Nothing stands behind zero. */
const worksOf = (view: OperationView, address: Address, { id, opensWorks }: OperationColumn, cell: OperationCell, row: string | null) => (
  opensWorks && cell.value
    ? address.carryTo(worksAddress(view.id), { figure: id, row, page: null, viewPage: address.text('page') })
    : undefined
);

/** The figures of the whole selection, not only of the page of rows below. */
export function OperationTotals({ view, address }: { view: OperationView; address: Address }) {
  const { columns, totals } = view;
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
        {figures.map(({ column, cell }) => {
          const href = worksOf(view, address, column, cell, null);
          return <FigureCard key={column.id} name={t(`operationViews.column.${column.id}`)} value={cellText(column, cell)} {...(href && { href })} />;
        })}
      </Grid>
    </VStack>
  );
}

function Cell({ column, cell, row, href }: { column: OperationColumn; cell: OperationCell; row: OperationRow; href: string | undefined }) {
  const { t } = useTranslation();
  const text = useCellText()(column, cell, row.timeZone);
  if (href) {
    return <Link href={href} label={t('dashboard.figure', { name: t(`operationViews.column.${column.id}`), count: text })}>{text}</Link>;
  }

  if (column.id === 'Number' && row.workOrderId && cell.text) {
    return <Link href={workOrderAddress(row.workOrderId)}>{text}</Link>;
  }

  // The server names the inspection only to whoever may read it with its answers and signatures.
  if (column.id === 'Title' && row.inspectionId && cell.text) {
    return <Link href={inspectionAddress(row.inspectionId)}>{text}</Link>;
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
export function OperationTable({ name, view, address, onStep }: { name: string; view: OperationView; address: Address; onStep: ChooseStep }) {
  const { columns, rows } = view;
  const { t } = useTranslation();
  const numberAt = columns.findIndex(({ id }) => id === 'Number');
  const steps = {
    key: 'actions',
    header: t('members.actions'),
    width: proportional(1, { minWidth: ACTIONS_WIDTH }),
    renderCell: ({ workOrderId, actions, cells }: OperationRow) => (
      workOrderId && actions && <StepMenu work={{ id: workOrderId, number: cells[numberAt]?.text ?? '', actions }} onStep={onStep} />
    ),
  };
  const hasSteps = rows.items.some(({ actions }) => actions !== null);
  return (
    <VStack gap={2}>
      {columns.some(({ kind }) => kind === 'Time') && <Text type="supporting" color="secondary">{t('operationViews.siteTimes')}</Text>}
      <FigureTable<OperationRow & Record<string, unknown>>
        aria-label={name}
        idKey="key"
        data={rows.items}
        columns={columns.flatMap((column, position) => [{
          key: column.id,
          header: t(`operationViews.column.${column.id}`),
          width: proportional(1, { minWidth: column.id === 'Title' ? TITLE_WIDTH : CELL_WIDTH }),
          renderCell: (row: OperationRow) => {
            const cell = row.cells[position] ?? {};
            return <Cell column={column} cell={cell} row={row} href={worksOf(view, address, column, cell, row.key)} />;
          },
          // The table is wider than most screens, so the steps stand beside the name and not at the far end.
        }, ...(hasSteps && column.id === 'Title' ? [steps] : [])])}
      />
    </VStack>
  );
}

import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SliceChart } from '../reportCatalogue/SliceChart';
import { useFigures } from '../reportCatalogue/useFigures';
import type { Address } from './filter';
import type { OperationCell, OperationPivot as Pivot, OperationRow, OperationView } from './operationViews';
import { useCellText } from './useCellText';

/** The narrowest columns, in pixels. */
const NAME_WIDTH = 220;
const CELL_WIDTH = 140;

interface Group { key: string; name: string; cells: ReadonlyMap<string, OperationRow> }

/**
 * The rows of a view once more, grouped and spread over the kinds of work or over the sites. The drawing and the table come from the same rows as the
 * list below. Each work stands in one row only, so rows of one group and one kind may be added up, and nothing is counted a second time. One figure is shown at a time, because works, minutes and a rate have no common scale.
 */
export function OperationPivot({ view: { columns, rows }, pivot, address }: { view: OperationView; pivot: Pivot; address: Address }) {
  const { t } = useTranslation();
  const cellText = useCellText();
  const { number } = useFigures();
  const measure = pivot.values.find((value) => value === address.text('measure')) ?? pivot.values[0];
  const figure = columns.find(({ id }) => id === measure);
  if (!figure) {
    return null;
  }

  const cellOf = (row: OperationRow, id: string): OperationCell => row.cells[columns.findIndex((column) => column.id === id)] ?? {};
  const textOf = (row: OperationRow, id: string) => {
    const column = columns.find((one) => one.id === id);
    return column ? cellText(column, cellOf(row, id), row.timeZone) : '';
  };
  const nameOf = (row: OperationRow) => pivot.rows.map((id) => textOf(row, id)).join(' · ');
  // A group of work has several kinds and a building several floors, each with a row of its own. Their numbers of works belong together in one cell.
  const isSameCell = (one: OperationRow, other: OperationRow) => (
    nameOf(one) === nameOf(other) && textOf(one, pivot.split) === textOf(other, pivot.split)
  );
  const added = (one: OperationRow, other: OperationRow): OperationRow => ({
    ...one,
    cells: one.cells.map((cell, index) => (
      pivot.values.some((id) => columns[index]?.id === id) ? { ...cell, value: (cell.value ?? 0) + (other.cells[index]?.value ?? 0) } : cell
    )),
  });
  const shown = pivot.split === 'WorkGroup'
    ? rows.items.reduce<OperationRow[]>((all, row) => (
      all.some((one) => isSameCell(one, row)) ? all.map((one) => (isSameCell(one, row) ? added(one, row) : one)) : [...all, row]
    ), [])
    : rows.items;
  const kinds = [...new Set(shown.map((row) => textOf(row, pivot.split)))];
  // Two teams can have the same name. Their rows are two groups, because one cell has room for one of them only.
  const groups = shown.reduce<Group[]>((all, row) => {
    const [name, kind] = [nameOf(row), textOf(row, pivot.split)];
    const group = all.find((one) => one.name === name && !one.cells.has(kind));
    return group
      ? all.map((one) => (one === group ? { ...one, cells: new Map([...one.cells, [kind, row]]) } : one))
      : [...all, { key: row.key, name, cells: new Map([[kind, row]]) }];
  }, []);
  const isBySite = pivot.split === 'Site';
  const hasOtherPages = rows.total > rows.items.length;
  const name = t(isBySite ? 'operationViews.pivotSitesTable' : 'operationViews.pivotTable', { figure: t(`operationViews.column.${figure.id}`) });
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t(isBySite ? 'operationViews.pivotSites' : 'operationViews.pivot')}</Heading>
      <Selector
        label={t('operationViews.measure')}
        value={figure.id}
        options={pivot.values.map((value) => ({ value, label: t(`operationViews.column.${value}`) }))}
        onChange={(value) => address.changeAll({ measure: value, page: address.text('page') })}
      />
      {hasOtherPages && <Text type="supporting" color="secondary">{t('operationViews.thisPage')}</Text>}
      <SliceChart
        name={name}
        shape="Bar"
        points={shown.map((row) => ({
          key: row.key, label: `${nameOf(row)} · ${textOf(row, pivot.split)}`, value: cellOf(row, figure.id).value ?? null, text: textOf(row, figure.id),
        }))}
        write={(value) => (value === null ? t('operationViews.nothing') : number(value))}
      />
      <Table<Group & Record<string, unknown>>
        aria-label={name}
        idKey="key"
        data={groups as (Group & Record<string, unknown>)[]}
        columns={[
          {
            key: 'name', header: pivot.rows.map((id) => t(`operationViews.column.${id}`)).join(' · '), width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ name: group }: Group) => <Text>{group}</Text>,
          },
          ...kinds.map((kind) => ({
            key: `kind:${kind}`, header: kind, width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ cells }: Group) => {
              const row = cells.get(kind);
              return <Text>{row ? textOf(row, figure.id) : t(isBySite || hasOtherPages ? 'operationViews.otherPage' : 'operationViews.noWork')}</Text>;
            },
          })),
        ]}
      />
    </VStack>
  );
}

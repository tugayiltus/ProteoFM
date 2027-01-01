import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Table, type TableColumn, type TableProps } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useNarrowScreen } from './useNarrowScreen';
import { useSharedWidth } from './useSharedWidth';

type Row = Record<string, unknown>;

function cellOf<T extends Row>({ key, renderCell }: TableColumn<T>, row: T) {
  const value = row[key];
  return renderCell ? renderCell(row) : <Text>{typeof value === 'string' || typeof value === 'number' ? value : '–'}</Text>;
}

/** One column that shows the first cell of a record and below it each other cell with the name of its column. */
function folded<T extends Row>([first, ...others]: TableColumn<T>[]): TableColumn<T>[] {
  return first === undefined ? [] : [{
    key: first.key,
    header: first.header,
    renderCell: (row) => (
      <VStack gap={1}>
        {cellOf(first, row)}
        {others.map((column) => {
          const cell = cellOf(column, row);
          // A record without an action gives an empty cell. The name of the column would then stand alone.
          return cell !== null && cell !== undefined && typeof cell !== 'boolean' && (
            <HStack key={column.key} gap={2} wrap="wrap" vAlign="start">
              {column.header && <Text type="supporting" color="secondary">{column.header}</Text>}
              {cell}
            </HStack>
          );
        })}
      </VStack>
    ),
  }];
}

/**
 * A table of records. On a narrow screen, or in a narrow part of a page, nothing of a record stands outside, because its cells stand
 * below each other.
 */
export function RecordTable<T extends Row>({ columns, isFolded = false, ...table }: TableProps<T> & { columns: TableColumn<T>[]; isFolded?: boolean }) {
  const isNarrow = useNarrowScreen();
  const { shared, fits } = useSharedWidth(columns);
  return <Table<T> {...table} columns={isNarrow || isFolded || !fits ? folded(columns) : shared} />;
}

import { HStack, VStack } from '@astryxdesign/core/Stack';
import { resolveColumnWidths, Table, type TableColumn, type TableProps } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { use } from 'react';
import { TakenWidth } from './groupForm';
import { useNarrowScreen } from './useNarrowScreen';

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
        {others.map((column) => (
          <HStack key={column.key} gap={2} wrap="wrap" vAlign="start">
            {column.header && <Text type="supporting" color="secondary">{column.header}</Text>}
            {cellOf(column, row)}
          </HStack>
        ))}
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
  const taken = use(TakenWidth);
  const needed = resolveColumnWidths(columns).tableMinWidth + taken;
  const fits = useMediaQuery(`(min-width: ${needed}px)`) || taken === 0;
  return <Table<T> {...table} columns={isNarrow || isFolded || !fits ? folded(columns) : columns} />;
}

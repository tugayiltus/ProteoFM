import { Table, type TableColumn, type TableProps } from '@astryxdesign/core/Table';
import { useSharedWidth } from './useSharedWidth';

/** A table of figures. People compare them down a column, so the columns stay on every screen, and a table that does not fit scrolls. */
export function FigureTable<T extends Record<string, unknown>>({ columns, ...table }: TableProps<T> & { columns: TableColumn<T>[] }) {
  return <Table<T> {...table} columns={useSharedWidth(columns).shared} />;
}

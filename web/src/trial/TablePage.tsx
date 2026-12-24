import { Pagination } from '@astryxdesign/core/Pagination';
import { Table, useTableSortable, useTableSortableState } from '@astryxdesign/core/Table';
import { useState } from 'react';
import { Page } from '../shell/Page';
import { useDates } from '../shell/useDates';

const ROWS = 200;
const PAGE_SIZE = 20;
const PRIORITIES = 5;
const DAY_MS = 86_400_000;
const FIRST_DAY = Date.UTC(2026, 0, 1);

const tasks = Array.from({ length: ROWS }, (_, index) => ({
  id: String(index + 1),
  task: `Task ${String(index + 1).padStart(3, '0')}`,
  priority: (index % PRIORITIES) + 1,
  due: new Date(FIRST_DAY + index * DAY_MS).toISOString().slice(0, 10),
}));

/** Only for development and tests: a long table with sorting and pages. */
export default function TablePage() {
  const { day } = useDates();
  const [page, setPage] = useState(1);
  const { sortedData, sortConfig } = useTableSortableState<(typeof tasks)[number]>({
    data: tasks,
    defaultSort: [{ sortKey: 'task', direction: 'ascending' }],
    allowUnsortedState: false,
  });
  const sort = useTableSortable<(typeof tasks)[number]>({
    ...sortConfig,
    onSortChange: (order) => {
      sortConfig.onSortChange(order);
      setPage(1);
    },
  });
  const start = (page - 1) * PAGE_SIZE;
  return (
    <Page title="Trial table">
      <Table
        data={sortedData.slice(start, start + PAGE_SIZE)}
        idKey="id"
        plugins={{ sort }}
        rowIndexStart={start + 1}
        rowCount={ROWS}
        columns={[
          { key: 'task', header: 'Task', sortable: true },
          { key: 'priority', header: 'Priority', sortable: true, align: 'end' },
          { key: 'due', header: 'Due date', sortable: true, renderCell: ({ due }) => day(due) },
        ]}
      />
      <Pagination page={page} onChange={setPage} totalItems={ROWS} pageSize={PAGE_SIZE} />
    </Page>
  );
}

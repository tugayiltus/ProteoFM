import { useTableSelection, useTableSelectionState } from '@astryxdesign/core/Table';
import { useState } from 'react';
import type { components } from '../../api/schema';
import type { WorkOrderItem } from './workOrders';

type BulkResult = components['schemas']['BulkResult'];
type Row = WorkOrderItem & Record<string, unknown>;
type Action = 'assign' | 'cancel';

export interface BulkDialogProps {
  /** The records in the version that the person has seen. */
  chosen: WorkOrderItem[];
  onDone: (results: BulkResult[]) => void;
  onClose: () => void;
}

/** The chosen rows of the list and what became of them. */
export function useBulk(rows: Row[], canChange: (row: Row) => boolean) {
  const [keys, setKeys] = useState<Set<string>>(new Set());
  const [open, setOpen] = useState<{ action: Action; chosen: Row[] }>();
  const [outcome, setOutcome] = useState<{ done: number; refused: { id: string; title: string; code: string }[] }>();
  // Only what stands on the page can be changed. Nobody shall change a record that they do not see.
  const chosen = rows.filter((row) => keys.has(row.id) && canChange(row));
  const selectedKeys = new Set(chosen.map(({ id }) => id));
  const { selectionConfig, selectionState } = useTableSelectionState<Row>({
    data: rows,
    idKey: 'id',
    getIsItemSelectable: canChange,
    selectedKeys,
    setSelectedKeys: (next) => setKeys(typeof next === 'function' ? next(selectedKeys) : next),
  });
  const plugin = useTableSelection<Row>({ ...selectionConfig, getRowLabel: ({ title }) => title });
  return {
    chosen,
    plugin,
    selection: selectionState,
    open,
    outcome,
    start: (action: Action) => {
      setOutcome(undefined);
      setOpen({ action, chosen });
    },
    close: () => setOpen(undefined),
    /** The refused records stay chosen, so that they can be tried again. */
    finish: (results: BulkResult[]) => {
      const refused = results.filter(({ isDone }) => !isDone).map(({ id, code }) => ({
        id, title: open?.chosen.find((row) => row.id === id)?.title ?? '', code: code ?? '',
      }));
      setKeys(new Set(refused.map(({ id }) => id)));
      setOutcome({ done: results.length - refused.length, refused });
    },
  };
}

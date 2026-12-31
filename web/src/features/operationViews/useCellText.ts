import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { useDates } from '../../shell/useDates';
import { useFigures } from '../reportCatalogue/useFigures';
import { typeName } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import type { OperationCell, OperationColumn } from './operationViews';

type ColumnId = components['schemas']['OperationColumnId'];

/** What stands for a name that a row does not have. */
const NAMELESS: Readonly<Partial<Record<ColumnId, 'noDepartment' | 'noTeam' | 'noPerson'>>> = {
  Department: 'noDepartment', Team: 'noTeam', Person: 'noPerson',
};

/** Whether a cell says anything. The columns that a total cannot have are empty and give no reason. */
export const isEmptyCell = (cell: OperationCell) => Object.values(cell).every((part) => part === null || part === undefined);

/**
 * Writes a cell in words, one way for each kind of column. What is missing is said with its reason, because nothing, unknown and zero are
 * three different answers.
 */
export function useCellText() {
  const { t } = useTranslation();
  const { day, timeZone: ownZone, dateTimeIn } = useDates();
  const { amount, number } = useFigures();
  const statusName = useStatusName();
  const known = ({ kind }: OperationColumn, cell: OperationCell, timeZone: string | null): string | null => {
    const value = cell.value ?? null;
    switch (kind) {
      case 'Text': return cell.text || null;
      case 'WorkType': return cell.workType ? typeName(t, cell.workType) : null;
      case 'Status': return cell.status ? statusName(cell.status) : null;
      case 'MaintenanceStatus': return cell.maintenanceStatus ? t(`maintenance.status.${cell.maintenanceStatus}`) : null;
      case 'Priority': return cell.priority ? t(`priority.${cell.priority}`) : null;
      case 'Works':
      case 'Number':
      case 'Rate': return value === null ? null : number(value);
      case 'Minutes': return value === null ? null : amount(value, 'Minutes');
      case 'Day': return cell.day ? day(cell.day) : null;
      case 'Time': return cell.at ? dateTimeIn(timeZone ?? ownZone, cell.at) : null;
      // Amounts of different currencies stand beside each other. A sum of them would be no money.
      case 'Money': return cell.amounts?.map(({ currency, amount: money }) => amount(money, 'Money', currency)).join(', ') || null;
    }
  };
  return (column: OperationColumn, cell: OperationCell, timeZone: string | null = null): string => {
    const text = known(column, cell, timeZone);
    if (cell.gap) {
      const reason = t(`operationViews.gap.${cell.gap}`);
      return text === null ? reason : `${text} (${reason})`;
    }

    return text ?? t(`operationViews.${NAMELESS[column.id] ?? 'nothing'}`);
  };
}

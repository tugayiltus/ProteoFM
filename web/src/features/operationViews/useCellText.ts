import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { useDates } from '../../shell/useDates';
import { useFigures } from '../reportCatalogue/useFigures';
import { typeName } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import type { OperationCell, OperationColumn } from './operationViews';
import { useHourText } from './useHourText';

type ColumnId = components['schemas']['OperationColumnId'];
type Term = NonNullable<components['schemas']['OperationTerm']>;

/** What stands for a name that a row does not have. */
const NAMELESS: Readonly<Partial<Record<ColumnId, 'noDepartment' | 'noTeam' | 'noPerson'>>> = {
  Department: 'noDepartment', Team: 'noTeam', Person: 'noPerson',
};

/** The reasons of a pause stand on the page of a work already. */
const HOLD_REASONS = {
  HeldForParts: 'Parts', HeldForAccess: 'Access', HeldForVendor: 'Vendor', HeldForApproval: 'Approval', HeldForOther: 'Other',
} as const;
const isHoldReason = (term: Term): term is keyof typeof HOLD_REASONS => term in HOLD_REASONS;

/** The use of a part in one running hour is so small that the usual two digits would write it as zero. */
const USE_DIGITS = 4;

/** Whether a cell says anything. The columns that a total cannot have are empty and give no reason. */
export const isEmptyCell = (cell: OperationCell) => Object.values(cell).every((part) => part === null || part === undefined);

/**
 * Writes a cell in words, one way for each kind of column. What is missing is said with its reason, because nothing, unknown and zero are
 * three different answers.
 */
export function useCellText() {
  const { t } = useTranslation();
  const { day, timeZone: ownZone, dateTimeIn } = useDates();
  const { amount, number, sliceName } = useFigures();
  const statusName = useStatusName();
  const hourText = useHourText();
  const termText = (term: Term) => (isHoldReason(term) ? t(`holdReason.${HOLD_REASONS[term]}`) : t(`operationViews.term.${term}`));
  const known = ({ id, kind }: OperationColumn, cell: OperationCell, timeZone: string | null): string | null => {
    const value = cell.value ?? null;
    switch (kind) {
      case 'Text': return cell.text || null;
      case 'WorkType': return cell.workType ? typeName(t, cell.workType) : null;
      case 'Status': return cell.status ? statusName(cell.status) : null;
      case 'MaintenanceStatus': return cell.maintenanceStatus ? t(`maintenance.status.${cell.maintenanceStatus}`) : null;
      case 'Priority': return cell.priority ? t(`priority.${cell.priority}`) : null;
      case 'Works':
      case 'Number': return value === null ? null : number(value);
      case 'Rate': return value === null ? null : number(value, id === 'UsePerHour' ? { maximumFractionDigits: USE_DIGITS } : {});
      case 'Minutes':
        if (value === null) {
          return null;
        }

        // A minus alone is easy to miss, so time that is over is said in words.
        return id === 'LeftMinutes' && value < 0
          ? t('operationViews.lateBy', { time: amount(-value, 'Minutes') })
          : amount(value, 'Minutes');
      case 'Percent':
        if (value === null) {
          return null;
        }

        // The difference of two shares is a number of points, not a share of anything.
        return id === 'RateDifference'
          ? t('operationViews.points', { value: number(value, { signDisplay: 'exceptZero', maximumFractionDigits: 1 }) })
          : amount(value, 'Percent');
      case 'Hour': return value === null ? null : hourText(value);
      case 'Term': return cell.term ? termText(cell.term) : null;
      case 'Unit': return cell.unit ? t(`parts.units.${cell.unit}`) : null;
      case 'Day':
        if (!cell.day) {
          return null;
        }

        return id === 'Month' ? sliceName({ name: '', on: cell.day }, 'Month') : day(cell.day);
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

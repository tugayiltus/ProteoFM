import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { isFieldError } from '../../shell/useForm';
import { refusalsOf } from './filter';

/** The names of the filters as they stand on the page. */
const FIELDS = {
  from: 'period.from',
  fromTime: 'operationViews.fromTime',
  to: 'period.to',
  toTime: 'operationViews.toTime',
  facilityId: 'members.site',
  workTypeId: 'approvals.workType',
  status: 'requests.status',
  departmentId: 'departments.department',
  teamId: 'approvals.team',
  priority: 'requestCategories.priority',
  assigneeId: 'workOrders.responsible',
  shiftId: 'operationViews.column.Shift',
  hour: 'operationViews.column.Hour',
  byPerson: 'operationViews.byPerson',
} as const;
const isField = (name: string): name is keyof typeof FIELDS => name in FIELDS;

/** Why there are no numbers. A refused filter is named, also one that has no place for an error of its own. */
export function OperationProblem({ error }: { error: unknown }) {
  const { t } = useTranslation();
  const refused = Object.entries(refusalsOf(error)).flatMap(([name, [code]]) => (
    isField(name) ? [`${t(FIELDS[name])}: ${t(`fieldError.${isFieldError(code) ? code : 'invalid'}`)}`] : []
  ));
  return <ProblemBanner error={error} {...(refused.length > 0 && { texts: { 'validation.failed': refused.join(' ') } })} />;
}

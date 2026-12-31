import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { fullName } from '../departments/departments';
import { useAllTeams } from '../teams/teams';
import { useAllDepartments } from './schedule';
import { useTypeOptions } from './useTypeOptions';

const FIELDS = ['Team', 'Department', 'WorkType'] as const;
interface Props {
  address: ReturnType<typeof useAddressFilter>;
  /** The filters that the page takes. Without this it takes all three. */
  fields?: readonly string[];
}

/** The team, the department and the type of the work. The choices stand in the address. */
export function QueueFilters({ address, fields = FIELDS }: Props) {
  const { t } = useTranslation();
  // One right shows teams and departments.
  const canSeeTeams = isAllowedSomewhere(useSignedIn(), 'ViewTeams');
  const { data: teams, error: teamsError } = useAllTeams(canSeeTeams);
  const { data: departments, error: departmentsError } = useAllDepartments(canSeeTeams);
  const { options: types, error: typesError } = useTypeOptions();
  return (
    <>
      <ProblemBanner error={teamsError ?? departmentsError ?? typesError} />
      {canSeeTeams && fields.includes('Team') && (
        <Selector
          label={t('approvals.team')}
          value={address.id('team')}
          placeholder={t('workOrders.anyTeam')}
          options={(teams ?? []).map(({ id, name }) => ({ value: id, label: name }))}
          onChange={(value) => address.change('team', value)}
          hasClear
          hasSearch
        />
      )}
      {canSeeTeams && fields.includes('Department') && (
        <Selector
          label={t('departments.department')}
          value={address.id('department')}
          placeholder={t('schedule.anyDepartment')}
          options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
          onChange={(value) => address.change('department', value)}
          hasClear
          hasSearch
        />
      )}
      {fields.includes('WorkType') && (
        <Selector
          label={t('approvals.workType')}
          value={address.id('type')}
          placeholder={t('procedures.anyWorkType')}
          options={types}
          onChange={(value) => address.change('type', value)}
          hasClear
          hasSearch
        />
      )}
    </>
  );
}

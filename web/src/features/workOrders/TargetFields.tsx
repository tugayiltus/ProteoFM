import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { DepartmentPicker, RecordPicker } from '../assets/RecordPicker';
import { useFindTargets } from './useFindTargets';
import type { useTarget } from './useTarget';
import type { TargetName } from './workOrders';

type Status = ReturnType<Form<TargetName>['field']>['status'];

interface Props {
  target: Omit<ReturnType<typeof useTarget>, 'clear'>;
  field: (name: TargetName) => { status?: Status };
  /** Without a site every member and every team is offered. */
  site: string | null;
}

/** The person, the team and the department for work in a site. */
export function TargetFields({ target, field, site }: Props) {
  const { t } = useTranslation();
  const { findPeople, findTeams } = useFindTargets(site);
  return (
    <VStack gap={4}>
      <RecordPicker
        label={t('approvals.person')}
        placeholder={t('workOrders.findTechnician')}
        none={t('people.none')}
        find={findPeople}
        value={target.person}
        onChange={target.choosePerson}
        status={field('assigneeId').status}
      />
      <RecordPicker
        label={t('approvals.team')}
        placeholder={t('approvals.findTeam')}
        none={t('teams.none')}
        find={findTeams}
        value={target.team}
        onChange={target.chooseTeam}
        status={field('teamId').status}
      />
      <DepartmentPicker value={target.department} onChange={target.chooseDepartment} status={field('departmentId').status} />
      <Text type="supporting" color="secondary">{t('workOrders.teamOrDepartment')}</Text>
    </VStack>
  );
}

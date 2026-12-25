import { VStack } from '@astryxdesign/core/Stack';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { DepartmentPicker, LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import type { useTarget } from './useTarget';
import type { TargetName } from './workOrders';

interface Props { target: ReturnType<typeof useTarget>; field: Form<TargetName>['field']; site: string }

/** The person, the team and the department for work in a site. */
export function TargetFields({ target, field, site }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const findPeople = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/assignees', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, site]);
  const findTeams = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, site]);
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
    </VStack>
  );
}

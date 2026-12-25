import { VStack } from '@astryxdesign/core/Stack';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PersonField } from '../assets/PersonField';
import { DepartmentPicker, LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import type { useTarget } from './useTarget';
import type { TargetName } from './workOrders';

interface Props { target: ReturnType<typeof useTarget>; field: Form<TargetName>['field']; site: string }

/** The person, the team and the department for work in a site. */
export function TargetFields({ target, field, site }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const findTeams = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, site]);
  return (
    <VStack gap={4}>
      {isAllowedIn(account, 'ViewMembers', site) && (
        <PersonField
          label={t('approvals.person')}
          person={target.person}
          onChange={target.choosePerson}
          site={site}
          canChoose
          status={field('assigneeId').status}
        />
      )}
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

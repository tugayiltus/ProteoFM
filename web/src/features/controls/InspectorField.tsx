import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { PeoplePicker } from '../members/PeoplePicker';

interface Props {
  site: string;
  person: Entry | null;
  onChange: (person: Entry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** Finds a person who can be given work in the site. */
export function TechnicianPicker({ site, person, onChange, status, label }: Props & { label: string }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/assignees', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, site]);
  return (
    <RecordPicker
      label={label}
      placeholder={t('workOrders.findTechnician')}
      none={t('people.none')}
      find={find}
      value={person}
      onChange={onChange}
      status={status}
      isRequired
    />
  );
}

/** The member who inspects. Whoever may not see the members, such as a planner, chooses among the technicians of the site. */
export function InspectorField(props: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { site, person, onChange, status } = props;
  const label = t('checks.inspector');
  return isAllowedIn(account, 'ViewMembers', site)
    ? (
      <PeoplePicker
        label={label}
        chosen={person ? [{ id: person.id, name: person.label, isActive: true }] : []}
        onChange={([one]) => onChange(one ? { id: one.id, label: one.name } : null)}
        isSingle
        worksIn={site}
        {...(status && { status })}
      />
    )
    : <TechnicianPicker {...props} label={label} />;
}

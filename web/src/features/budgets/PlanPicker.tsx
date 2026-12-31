import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { useOrgId, type Entry } from '../assets/assets';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';

/** Chooses one maintenance plan that makes work now. `title` is the name of a plan that came with the address, as far as it is known. */
export function PlanPicker({ value, title, site, onChange }: {
  value: string | null; title: string | undefined; site: string | null; onChange: (id: string | null) => void;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [chosen, setChosen] = useState<Entry | null>(null);
  const find = useMemo(() => async (search: string) => {
    const query = {
      ...(search.trim() && { search: search.trim() }), ...(site && { facilityId: site }), state: 'Active' as const, pageSize: LARGEST_ANSWER,
    };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/maintenance-plans', { params: { path: { orgId }, query } }));
    return items.map(({ id, title: name, asset }): Entry => ({ id, label: `${name} · ${asset.name}` }));
  }, [orgId, site]);
  const known = (id: string): Entry => (chosen?.id === id ? chosen : { id, label: title ?? t('budgetScenario.chosenPlan') });
  return (
    <RecordPicker
      label={t('maintenance.plan')}
      placeholder={t('budgetScenario.findPlan')}
      none={t('budgetScenario.noPlan')}
      find={find}
      value={value === null ? null : known(value)}
      onChange={(plan) => {
        setChosen(plan);
        onChange(plan?.id ?? null);
      }}
      status={undefined}
    />
  );
}

import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';

/** Finds a vendor that is in use. */
export function VendorPicker({ value, onChange, status, isRequired = false }: {
  value: Entry | null; onChange: (vendor: Entry | null) => void; status?: ReturnType<Form<string>['field']>['status']; isRequired?: boolean;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), isActive: true, pageSize: LARGEST_ANSWER };
    return (await unwrap(api.GET('/api/v1/orgs/{orgId}/vendors', { params: { path: { orgId }, query } }))).items
      .map(({ id, name }): Entry => ({ id, label: name }));
  }, [orgId]);
  return (
    <RecordPicker
      label={t('vendors.vendor')}
      placeholder={t('common.choose')}
      none={t('vendors.none')}
      find={find}
      value={value}
      onChange={onChange}
      status={status}
      isRequired={isRequired}
    />
  );
}

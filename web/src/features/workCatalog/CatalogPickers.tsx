import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { typeName, useTypeSearch } from './workCatalog';

interface Props {
  value: Entry | null;
  onChange: (entry: Entry | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** The active work types, found by their name in the language of the person. */
export function WorkTypePicker({ isRequired = true, ...props }: Props & { isRequired?: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const searchTypes = useTypeSearch();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...searchTypes(search), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-types', { params: { path: { orgId }, query } }));
    return items.map((one) => ({ id: one.id, label: typeName(t, one) }));
  }, [orgId, searchTypes, t]);
  return (
    <RecordPicker
      {...props}
      label={t('approvals.workType')}
      placeholder={t('approvals.findType')}
      none={t('workTypes.none')}
      find={find}
      isRequired={isRequired}
    />
  );
}

/** The active categories of requests. */
export function RequestCategoryPicker({ isRequired, offered, ...props }: Props & {
  isRequired: boolean;
  /** The only categories to choose from. Without them the server looks through all active ones. */
  offered?: readonly Entry[];
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    if (offered) {
      const wanted = search.trim().toLocaleLowerCase();
      return offered.filter(({ label }) => label.toLocaleLowerCase().includes(wanted));
    }

    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/request-categories', { params: { path: { orgId }, query } }));
    return items.map(({ id, name }) => ({ id, label: name }));
  }, [orgId, offered]);
  return (
    <RecordPicker
      {...props}
      label={t('requests.category')}
      placeholder={t('requests.findCategory')}
      none={t('requestCategories.none')}
      find={find}
      isRequired={isRequired}
    />
  );
}

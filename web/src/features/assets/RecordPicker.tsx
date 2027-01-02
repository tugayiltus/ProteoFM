import { Typeahead, type SearchSource } from '@astryxdesign/core/Typeahead';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { fullName } from '../departments/departments';
import { assetEntry, useOrgId, type Entry } from './assets';

/** So many records does a picker show at once. */
export const LARGEST_ANSWER = 20;

interface Props<T extends Entry = Entry> {
  value: T | null;
  onChange: (entry: T | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** Finds one record on the server while the person types. */
export function RecordPicker<T extends Entry>({ label, placeholder, none, find, value, onChange, status, isRequired = false }: Props<T> & {
  label: string; placeholder: string; none: string; find: (search: string) => Promise<T[]>; isRequired?: boolean;
}) {
  const { t } = useTranslation();
  // The list does not open without entries, so the field itself says why nothing happens.
  const [isEmpty, setIsEmpty] = useState(false);
  const source = useMemo((): SearchSource<T> => ({
    search: (text) => find(text),
    bootstrap: async () => {
      const entries = await find('');
      setIsEmpty(entries.length === 0);
      return entries;
    },
  }), [find]);
  return (
    <Typeahead
      label={label}
      placeholder={placeholder}
      searchSource={source}
      value={value}
      onChange={onChange}
      maxMenuItems={LARGEST_ANSWER}
      emptySearchText={none}
      hasEntriesOnFocus
      isRequired={isRequired}
      hasClear
      {...(isEmpty && value === null && { description: t('common.nothingToChoose') })}
      {...(status && { status })}
    />
  );
}

interface SiteProps extends Props { site: string; ownId?: string | undefined }

/** Finds an active asset of the site. */
export function AssetPicker({ site, ownId, ...props }: SiteProps & { label: string; placeholder: string; isRequired?: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), facilityId: site, active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId }, query } }));
    return items.filter(({ id }) => id !== ownId).map((item) => assetEntry(t, item));
  }, [orgId, site, ownId, t]);
  return <RecordPicker {...props} none={t('assets.none')} find={find} />;
}

/** Finds the asset that this one is a part of, in the same site. */
export function ParentPicker(props: SiteProps) {
  const { t } = useTranslation();
  return <AssetPicker {...props} label={t('assets.parent')} placeholder={t('assets.noParent')} />;
}

/** Finds an active department. The label says whose it is where a form asks for more than one. */
export function DepartmentPicker({ label, ...props }: Props & { label?: string; isRequired?: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/departments', { params: { path: { orgId }, query } }));
    return items.map(({ id, path, name }) => ({ id, label: fullName(path, name) }));
  }, [orgId]);
  return <RecordPicker {...props} label={label ?? t('departments.department')} placeholder={t('assets.noDepartment')} none={t('departments.none')} find={find} />;
}

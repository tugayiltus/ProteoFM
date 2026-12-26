import { Typeahead, type SearchSource } from '@astryxdesign/core/Typeahead';
import type { TFunction } from 'i18next';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sampleName } from '../../shell/samples';
import type { Form } from '../../shell/useForm';
import type { CategoryItem } from '../categories/categories';
import { useOrgId } from './assets';

const LARGEST_ANSWER = 20;

interface Entry { id: string; label: string; category: CategoryItem }

const toEntry = (t: TFunction, category: CategoryItem): Entry => ({ id: category.id, label: sampleName(t, category), category });

interface Props {
  value: CategoryItem | null;
  onChange: (category: CategoryItem | null) => void;
  /** A filter also finds categories that new assets cannot use any more. */
  isFilter?: boolean;
  status?: ReturnType<Form<string>['field']>['status'];
}

/** Finds a category by name or code. */
export function CategoryPicker({ value, onChange, isFilter = false, status }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const source = useMemo((): SearchSource<Entry> => {
    const find = async (search: string) => {
      const query = { ...(search.trim() && { search: search.trim() }), ...(!isFilter && { active: true }), pageSize: LARGEST_ANSWER };
      const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/asset-categories', { params: { path: { orgId }, query } }));
      return items.map((item) => toEntry(t, item));
    };
    return { search: (text) => find(text), bootstrap: () => find('') };
  }, [orgId, isFilter, t]);
  return (
    <Typeahead
      label={t('categories.category')}
      placeholder={isFilter ? t('assets.anyCategory') : t('common.choose')}
      searchSource={source}
      value={value && toEntry(t, value)}
      onChange={(entry) => onChange(entry?.category ?? null)}
      maxMenuItems={LARGEST_ANSWER}
      emptySearchText={t('categories.none')}
      hasEntriesOnFocus
      hasClear={isFilter}
      isRequired={!isFilter}
      {...(status && { status })}
    />
  );
}

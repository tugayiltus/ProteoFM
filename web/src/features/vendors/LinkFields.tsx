import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { Tokenizer } from '@astryxdesign/core/Tokenizer';
import type { SearchSource } from '@astryxdesign/core/Typeahead';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { partLabel } from '../parts/parts';

type Field = ReturnType<Form<string>['field']>;

/** A form keeps text only, so several choices stand in one value. An id holds no comma. */
const SEPARATOR = ',';
export const joined = (ids: readonly string[]) => ids.join(SEPARATOR);
export const listOf = (value: string | undefined) => (value ? value.split(SEPARATOR) : []);

/** Several choices out of a short list. */
export function ChoicesField({ label, description, placeholder, options, field }: {
  label: string; description?: string; placeholder: string; options: { value: string; label: string }[]; field: Field;
}) {
  return (
    <MultiSelector
      label={label}
      {...(description && { description })}
      placeholder={placeholder}
      options={options}
      value={listOf(field.value)}
      onChange={(ids) => field.onChange(joined(ids))}
      triggerDisplay="labels"
      hasSearch
      isRequired={field.isRequired}
      {...(field.status && { status: field.status })}
    />
  );
}

/** Several records that the server finds while the person types. */
function RecordsField({ label, description, placeholder, none, find, first, field }: {
  label: string; description: string; placeholder: string; none: string;
  find: (search: string) => Promise<Entry[]>;
  /** The records with their names, as they were chosen before. */
  first: Entry[];
  field: Field;
}) {
  const [entries, setEntries] = useState(first);
  const source = useMemo((): SearchSource<Entry> => ({ search: find, bootstrap: () => find('') }), [find]);
  return (
    <Tokenizer<Entry>
      label={label}
      description={description}
      placeholder={placeholder}
      searchSource={source}
      value={entries}
      onChange={(next) => {
        setEntries(next);
        field.onChange(joined(next.map(({ id }) => id)));
      }}
      maxMenuItems={LARGEST_ANSWER}
      emptySearchText={none}
      hasEntriesOnFocus
      {...(field.status && { status: field.status })}
    />
  );
}

/** The parts that the vendor delivers or uses. */
export function PartsField({ first, field }: { first: Entry[]; field: Field }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), isActive: true, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/parts', { params: { path: { orgId }, query } }));
    return items.map(({ id, sku, name }) => ({ id, label: partLabel({ sku, name }) }));
  }, [orgId]);
  return (
    <RecordsField
      label={t('vendors.parts')}
      description={t('vendors.partsHelp')}
      placeholder={t('parts.find')}
      none={t('parts.none')}
      find={find}
      first={first}
      field={field}
    />
  );
}

/** The assets that the vendor takes care of. A purchaser may only see the names of assets, so only they are asked for. */
export function AssetsField({ first, field }: { first: Entry[]; field: Field }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/assets/lookup', { params: { path: { orgId }, query } }));
    return items.filter(({ isSample }) => !isSample).map(({ id, code, name }) => ({ id, label: `${code} · ${name}` }));
  }, [orgId]);
  return (
    <RecordsField
      label={t('vendors.assets')}
      description={t('vendors.assetsHelp')}
      placeholder={t('vendors.findAsset')}
      none={t('assets.none')}
      find={find}
      first={first}
      field={field}
    />
  );
}

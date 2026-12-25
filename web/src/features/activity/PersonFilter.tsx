import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';

/** Finds the person whose actions the list shows. Somebody who has left has done things too. */
export function PersonFilter({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const id = address.text('person');
  // The address knows only the id, so a page that was opened with it cannot say the name.
  const entryOf = (person: string | null): Entry | null => (person ? { id: person, label: t('activity.chosenPerson') } : null);
  const [value, setValue] = useState(() => entryOf(id));
  const [known, setKnown] = useState(id);
  // The address follows a choice a moment later. Until then the field keeps the choice, and with it the focus.
  if (id !== known) {
    setKnown(id);
    if (id !== (value?.id ?? null)) {
      setValue(entryOf(id));
    }
  }

  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/members', { params: { path: { orgId }, query } }));
    return items.map(({ id, displayName }) => ({ id, label: displayName }));
  }, [orgId]);
  return (
    <RecordPicker
      label={t('members.person')}
      placeholder={t('activity.anyPerson')}
      none={t('members.none')}
      find={find}
      value={value}
      onChange={(entry) => {
        setValue(entry);
        address.change('person', entry?.id ?? null);
      }}
      status={undefined}
    />
  );
}

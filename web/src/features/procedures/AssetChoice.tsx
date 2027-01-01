import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { assetEntry, useAsset, useOrgId, type Entry } from '../assets/assets';

/**
 * The asset that a step or a list is about. A procedure belongs to no site, so without one every asset that the person may see
 * is offered.
 */
export function AssetChoice({ value, onChange, placeholder, site }: {
  value: string | null; onChange: (id: string | null) => void; placeholder?: string; site?: string;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  /** The asset as it was chosen here. The draft holds only the id. */
  const [chosen, setChosen] = useState<Entry | null>(null);
  const { data, isPending } = useAsset(chosen?.id === value ? null : value);
  const find = useMemo(() => async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), ...(site && { facilityId: site }), active: true, pageSize: LARGEST_ANSWER };
    return (await unwrap(api.GET('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId }, query } }))).items
      .map((asset) => assetEntry(t, asset));
  }, [orgId, site, t]);
  const entryOf = (id: string): Entry => {
    if (chosen?.id === id) {
      return chosen;
    }

    return data ? assetEntry(t, data) : { id, label: t(isPending ? 'common.loading' : 'procedures.contents.unknownAsset') };
  };
  return (
    <RecordPicker
      label={t('procedures.part.asset')}
      placeholder={placeholder ?? t('procedures.contents.noAsset')}
      none={t('assets.none')}
      find={find}
      value={value === null ? null : entryOf(value)}
      onChange={(asset) => {
        setChosen(asset);
        onChange(asset?.id ?? null);
      }}
      status={undefined}
    />
  );
}

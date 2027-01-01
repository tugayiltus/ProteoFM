import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack } from '@astryxdesign/core/Stack';
import { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import type { Form } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { assetEntry, placeName, useOrgId } from '../assets/assets';
import type { Place } from './place';
import type { RequestAsset } from './requests';

interface Props {
  asset: RequestAsset | null;
  onOtherPlace: () => void;
  place: Place | null;
  onPlace: (place: Place | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** Where it is: the asset of the scanned label, or a place that the person looks for. */
export function RequestPlace({ asset, onOtherPlace, place, onPlace, status }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const findPlaces = useMemo(() => async (search: string): Promise<Place[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/requests/locations', { params: { path: { orgId }, query } }));
    return items.map(({ id, facilityId, path }) => ({ id, facilityId, label: placeName(path) }));
  }, [orgId]);
  return (
    <SettingsGroup title={t('requests.where')} help={t(asset ? 'requests.assetHelp' : 'requests.whereHelp')}>
      {asset ? (
        <>
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('requests.asset')}>{assetEntry(t, asset).label}</MetadataListItem>
            <MetadataListItem label={t('requests.place')}>{placeName(asset.path)}</MetadataListItem>
          </MetadataList>
          <HStack><Button label={t('requests.otherPlace')} onClick={onOtherPlace} /></HStack>
        </>
      ) : (
        <RecordPicker
          label={t('requests.place')}
          placeholder={t('requests.findPlace')}
          none={t('requests.noPlace')}
          find={findPlaces}
          value={place}
          onChange={onPlace}
          status={status}
          isRequired
        />
      )}
    </SettingsGroup>
  );
}

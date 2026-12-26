import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useForm } from '../../shell/useForm';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { assetEntry, placeName, useOrgId, type Entry } from '../assets/assets';
import { CreationConditions } from '../fieldRules/CreationConditions';
import { useCreationConditions } from '../fieldRules/creation';
import { RequestCategoryPicker } from '../workCatalog/CatalogPickers';
import { requestAddress, REQUESTS_ADDRESS, useRefreshRequests, useRequestAsset, useRequestLocation, type RequestAsset, type RequestLocation } from './requests';

type Place = Entry & { facilityId: string };

const placeEntry = ({ id, facilityId, path }: RequestLocation): Place => ({ id, facilityId, label: placeName(path) });

/** The form starts with the asset or the place of a scanned label. */
function RequestForm({ scanned, startPlace }: { scanned: RequestAsset | null; startPlace: RequestLocation | null }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshRequests();
  const [asset, setAsset] = useState(scanned);
  const [place, setPlace] = useState<Place | null>(scanned
    ? { id: scanned.locationId ?? scanned.facilityId, facilityId: scanned.facilityId, label: placeName(scanned.path) }
    : startPlace && placeEntry(startPlace));
  const [category, setCategory] = useState<Entry | null>(null);
  const creation = useCreationConditions(null);
  const { isAlreadySent, create } = useCreateOnce();
  const form = useForm({
    initial: { place: place?.id ?? '', categoryId: '', title: '', description: '' },
    required: ['place', 'categoryId', 'title', 'description'],
    serverNames: { place: 'locationId' },
    submit: async (values) => {
      const id = await create((headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/requests', {
        params: { path: { orgId } },
        headers,
        body: {
          facilityId: place?.facilityId ?? '',
          // The place of an asset is known to the server.
          locationId: asset || values.place === place?.facilityId ? null : values.place,
          assetId: asset?.id ?? null,
          categoryId: values.categoryId,
          title: values.title.trim(),
          description: values.description.trim(),
          ...creation.body,
        },
      })));
      await refresh();
      if (id) {
        await navigate(requestAddress(id), { replace: true });
      }
    },
  });
  const findPlaces = useMemo(() => async (search: string): Promise<Place[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/requests/locations', { params: { path: { orgId }, query } }));
    return items.map(placeEntry);
  }, [orgId]);
  if (isAlreadySent) {
    return <Banner role="status" status="success" container="card" title={t('requests.alreadySent')} />;
  }

  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('requests.where')} help={t(asset ? 'requests.assetHelp' : 'requests.whereHelp')}>
            {asset ? (
              <>
                <MetadataList>
                  <MetadataListItem label={t('requests.asset')}>{assetEntry(asset).label}</MetadataListItem>
                  <MetadataListItem label={t('requests.place')}>{placeName(asset.path)}</MetadataListItem>
                </MetadataList>
                <HStack><Button label={t('requests.otherPlace')} onClick={() => setAsset(null)} /></HStack>
              </>
            ) : (
              <RecordPicker
                label={t('requests.place')}
                placeholder={t('requests.findPlace')}
                none={t('requests.noPlace')}
                find={findPlaces}
                value={place}
                onChange={(next) => {
                  setPlace(next);
                  form.set('place', next?.id ?? '');
                }}
                status={form.field('place').status}
                isRequired
              />
            )}
          </SettingsGroup>
          <SettingsGroup title={t('requests.what')} help={t('requests.whatHelp')}>
            <RequestCategoryPicker
              value={category}
              onChange={(next) => {
                setCategory(next);
                form.set('categoryId', next?.id ?? '');
              }}
              status={form.field('categoryId').status}
              isRequired
            />
            <TextInput {...form.field('title')} label={t('requests.subject')} />
            <TextArea {...form.field('description')} label={t('requests.description')} />
            <Text type="supporting" color="secondary">{t('requests.photosLater')}</Text>
          </SettingsGroup>
          <CreationConditions creation={creation} error={form.error} />
          <HStack><Button type="submit" variant="primary" label={t('requests.send')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}

/** A new request. The address of a scanned label fills in the asset and its place, or only a place. */
export default function NewRequestPage() {
  const { t } = useTranslation();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const locationId = assetId ? null : address.get('location');
  const asset = useRequestAsset(assetId);
  const location = useRequestLocation(locationId);
  // The form stays open for another place.
  const isClosed = location.data === null;
  const error = asset.error ?? location.error;
  const isReady = (!assetId || asset.data) && (!locationId || location.data !== undefined);
  return (
    <Page title={t('requests.new')} actions={<Link href={REQUESTS_ADDRESS}>{t('requests.all')}</Link>}>
      <ProblemBanner error={error} />
      {isClosed && <Banner status="warning" container="card" title={t('locations.notHere')} />}
      {!isReady && !error && <Spinner label={t('common.loading')} />}
      {isReady && <RequestForm key={assetId ?? locationId} scanned={asset.data ?? null} startPlace={location.data ?? null} />}
    </Page>
  );
}

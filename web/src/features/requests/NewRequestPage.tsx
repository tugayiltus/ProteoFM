import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { useRecordedWords } from '../assistance/recording';
import { CatalogRequest } from './CatalogRequest';
import { SimpleRequest } from './SimpleRequest';
import { useIsCatalogOn } from './catalog';
import { placeEntry, placeOf, type Draft } from './place';
import { REQUESTS_ADDRESS, useRequestAsset, useRequestLocation, type RequestAsset, type RequestLocation } from './requests';

/** Both forms start with the asset or the place of a scanned label. */
function Request({ scanned, startPlace }: { scanned: RequestAsset | null; startPlace: RequestLocation | null }) {
  const { t } = useTranslation();
  const catalog = useIsCatalogOn();
  // Not every subject has a service. What was already said goes along to the simple form and back.
  const [draft, setDraft] = useState<Draft>({
    asset: scanned, place: scanned ? placeOf(scanned) : startPlace && placeEntry(startPlace), title: '', description: '',
  });
  const [chosen, setChosen] = useState<'simple' | 'services' | null>(null);
  const words = useRecordedWords();
  if (!catalog.isSuccess) {
    return catalog.error ? <ProblemBanner error={catalog.error} /> : <Spinner label={t('common.loading')} />;
  }

  const go = (to: 'simple' | 'services', said: Partial<Draft>) => {
    setDraft((current) => ({ ...current, ...said }));
    setChosen(to);
  };
  return chosen === 'services' || (chosen === null && catalog.data)
    ? <CatalogRequest draft={draft} words={words} isReturn={chosen !== null} onWithoutService={(said) => go('simple', said)} />
    : <SimpleRequest draft={draft} words={words} isCatalogOn={catalog.data || chosen !== null} onServices={(said) => go('services', said)} />;
}

/**
 * A new request. The address of a scanned label fills in the asset and its place, or only a place.
 * Another organization starts it again, so nothing that was entered for the first one stays.
 */
export default function NewRequestPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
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
      {isReady && (
        <Request key={`${orgId}/${assetId ?? locationId ?? ''}`} scanned={asset.data ?? null} startPlace={location.data ?? null} />
      )}
    </Page>
  );
}

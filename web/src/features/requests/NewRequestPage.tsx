import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useOrgId } from '../assets/assets';
import { CatalogRequest } from './CatalogRequest';
import { SimpleRequest } from './SimpleRequest';
import { useIsCatalogOn } from './catalog';
import { placeOf, type Draft } from './place';
import { REQUESTS_ADDRESS, SUBJECT, useRequestAsset, type RequestAsset } from './requests';

function Request({ scanned }: { scanned: RequestAsset | null }) {
  const { t } = useTranslation();
  const catalog = useIsCatalogOn();
  // Not every subject has a service. What was already said goes along to the simple form and back.
  const [draft, setDraft] = useState<Draft>({ asset: scanned, place: scanned && placeOf(scanned), title: '', description: '' });
  const [chosen, setChosen] = useState<'simple' | 'services' | null>(null);
  if (!catalog.isSuccess) {
    return catalog.error ? <ProblemBanner error={catalog.error} /> : <Spinner label={t('common.loading')} />;
  }

  const go = (to: 'simple' | 'services', said: Partial<Draft>) => {
    setDraft((current) => ({ ...current, ...said }));
    setChosen(to);
  };
  return chosen === 'services' || (chosen === null && catalog.data)
    ? <CatalogRequest draft={draft} isReturn={chosen !== null} onWithoutService={(said) => go('simple', said)} />
    : <SimpleRequest draft={draft} isCatalogOn={catalog.data || chosen !== null} onServices={(said) => go('services', said)} />;
}

/**
 * A new request. The address of a scanned label fills in the asset and its place.
 * Another organization starts it again, so nothing that was entered for the first one stays.
 */
export default function NewRequestPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [address] = useSearchParams();
  const assetId = address.get(SUBJECT);
  const { data, error } = useRequestAsset(assetId);
  return (
    <Page title={t('requests.new')} actions={<Link href={REQUESTS_ADDRESS}>{t('requests.all')}</Link>}>
      <ProblemBanner error={error} />
      {assetId && !data && !error && <Spinner label={t('common.loading')} />}
      {(!assetId || data) && <Request key={`${orgId}/${assetId ?? ''}`} scanned={data ?? null} />}
    </Page>
  );
}

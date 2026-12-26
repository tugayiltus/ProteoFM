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
import type { Place } from './place';
import { REQUESTS_ADDRESS, useRequestAsset, type RequestAsset } from './requests';

function Request({ scanned }: { scanned: RequestAsset | null }) {
  const { t } = useTranslation();
  const catalog = useIsCatalogOn();
  // Not every subject has a service. The place that was already chosen goes along.
  const [simple, setSimple] = useState<{ asset: RequestAsset | null; place: Place | null } | null>(null);
  if (!catalog.isSuccess) {
    return catalog.error ? <ProblemBanner error={catalog.error} /> : <Spinner label={t('common.loading')} />;
  }

  if (simple) {
    return <SimpleRequest scanned={simple.asset} chosen={simple.place} />;
  }

  return catalog.data
    ? <CatalogRequest scanned={scanned} onWithoutService={(asset, place) => setSimple({ asset, place })} />
    : <SimpleRequest scanned={scanned} />;
}

/**
 * A new request. The address of a scanned label fills in the asset and its place.
 * Another organization starts it again, so nothing that was entered for the first one stays.
 */
export default function NewRequestPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [address] = useSearchParams();
  const assetId = address.get('asset');
  const { data, error } = useRequestAsset(assetId);
  return (
    <Page title={t('requests.new')} actions={<Link href={REQUESTS_ADDRESS}>{t('requests.all')}</Link>}>
      <ProblemBanner error={error} />
      {assetId && !data && !error && <Spinner label={t('common.loading')} />}
      {(!assetId || data) && <Request key={`${orgId}/${assetId ?? ''}`} scanned={data ?? null} />}
    </Page>
  );
}

import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetList } from './AssetList';
import { TRANSFERS_ADDRESS } from './transfers';

/** All assets in the sites that this person can see. */
export default function AssetsPage() {
  const { t } = useTranslation();
  const canAdd = isAllowedSomewhere(useSignedIn(), 'ManageAssets');
  return (
    <Page
      title={t('assets.title')}
      actions={(
        <>
          {canAdd && <Button label={t('assets.add')} variant="primary" href="/assets/new" />}
          <Button label={t('nav.scan')} variant="secondary" href="/scan" />
          <Link href="/assets/critical">{t('assets.criticalTitle')}</Link>
          <Link href={TRANSFERS_ADDRESS}>{t('transfers.title')}</Link>
        </>
      )}
    >
      <AssetList />
    </Page>
  );
}

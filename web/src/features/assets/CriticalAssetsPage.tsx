import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { AssetList } from './AssetList';

/** The assets in use that the most depends on. */
export default function CriticalAssetsPage() {
  const { t } = useTranslation();
  return (
    <Page title={t('assets.criticalTitle')} actions={<Link href="/assets">{t('assets.all')}</Link>}>
      <AssetList isCritical />
    </Page>
  );
}
